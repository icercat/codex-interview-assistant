using System.Diagnostics;
using System.Net.Http;
using System.Reflection;

namespace InterviewAssistant.Desktop.Views;

internal static class UpdatePanel
{
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    internal static Border Build(Window window, Controller controller)
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
        var root = PortableInstall.FindRoot(AppContext.BaseDirectory);
        if (root != null)
        {
            var relativeData = Path.GetRelativePath(Path.Combine(root, "app"), controller.Store.Root);
            if (!Path.IsPathRooted(relativeData) && relativeData != ".." &&
                !relativeData.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                root = null;
        }
        var message = UI.Text(root != null ? "更新會在目前資料夾安裝，完成後自動重新開啟。" :
            "這個版本未從完整可攜包啟動，可到 GitHub 版本頁下載。", 13, true);
        PortableUpdate? update = null;
        var service = new PortableUpdates(Http);
        var cancel = UI.Button("取消下載", () => { });
        cancel.IsEnabled = false;
        Button? check = null;
        var download = UI.Button("下載並安裝", () => { }, primary: true);
        download.IsEnabled = false;
        check = UI.AsyncButton("檢查更新", async () =>
        {
            download.IsEnabled = false;
            update = null;
            message.Text = "正在檢查更新…";
            try
            {
                update = await service.CheckAsync(version, default);
                message.Text = update == null ? "目前沒有可下載的更新。" : $"可下載 v{update.Version}（{update.Bytes / 1048576d:F0} MB）。";
                download.IsEnabled = update != null && root != null;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                message.Text = "無法檢查更新，請稍後重試或開啟版本頁。";
            }
        }, controller);
        download.Click += async (_, _) =>
        {
            if (update is not { } selected || root == null) return;
            if (!controller.TryBeginUpdate())
            {
                message.Text = controller.IsPreparingUpdate ? "更新準備中。" : "請先結束會議及目前的工作，再安裝更新。";
                return;
            }
            using var cancellation = new CancellationTokenSource();
            void Cancel(object sender, RoutedEventArgs e) => cancellation.Cancel();
            void OnClosed(object? sender, EventArgs e) => cancellation.Cancel();
            cancel.Click += Cancel;
            window.Closed += OnClosed;
            check.IsEnabled = download.IsEnabled = false;
            cancel.IsEnabled = true;
            bool downloading = true;
            bool handedOff = false;
            string? stage = null;
            message.Text = "正在下載更新…";
            try
            {
                stage = PortableInstall.CreateStage(root);
                var archive = Path.Combine(stage, selected.FileName);
                await service.DownloadAsync(selected, archive,
                    new Progress<double>(p => { if (downloading) message.Text = $"正在下載更新… {p:F0}%"; }), cancellation.Token);
                downloading = false;
                message.Text = "驗證完成，正在解壓更新…";
                await Task.Run(() => PortableInstall.Extract(stage, archive), cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                File.Delete(archive);
                await controller.SaveBeforeUpdateAsync();
                cancellation.Token.ThrowIfCancellationRequested();
                var helper = Path.Combine(stage, PortableInstall.ExecutableName);
                File.Copy(Path.Combine(root, PortableInstall.ExecutableName), helper);
                using var previous = Process.GetCurrentProcess();
                var start = new ProcessStartInfo(helper)
                {
                    WorkingDirectory = stage, UseShellExecute = false, CreateNoWindow = true
                };
                start.ArgumentList.Add("--apply-update");
                start.ArgumentList.Add(previous.Id.ToString());
                start.ArgumentList.Add(previous.StartTime.ToUniversalTime().Ticks.ToString());
                using var updater = Process.Start(start) ?? throw new IOException("無法啟動更新程序。");
                handedOff = true;
                Application.Current.Shutdown();
            }
            catch (OperationCanceledException)
            {
                message.Text = cancellation.IsCancellationRequested ? "已取消下載。" : "下載逾時，請重試。";
            }
            catch (InvalidDataException e) { message.Text = e.Message; }
            catch (InvalidOperationException e) { message.Text = e.Message; }
            catch (Exception e) when (e is IOException or HttpRequestException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                message.Text = "下載未完成，請確認網路及儲存位置後重試。";
            }
            finally
            {
                downloading = false;
                cancel.Click -= Cancel;
                window.Closed -= OnClosed;
                cancel.IsEnabled = false;
                if (!handedOff)
                {
                    controller.FinishUpdatePreparation();
                    if (stage != null)
                    {
                        try { PortableInstall.DiscardUnusedStage(stage); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    check.IsEnabled = download.IsEnabled = true;
                }
            }
        };
        var releasePage = UI.Button("開啟版本頁", () =>
            Process.Start(new ProcessStartInfo(PortableUpdates.ReleasePage) { UseShellExecute = true }));
        return UI.Group("軟體更新", UI.Row("目前版本", "", UI.Text($"v{version.ToString(3)}")), message,
            UI.Actions(check, download, cancel), releasePage);
    }
}
