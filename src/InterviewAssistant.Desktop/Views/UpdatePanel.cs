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
        var message = UI.Text("按「檢查更新」查詢 GitHub。", 13, true);
        PortableUpdate? update = null;
        var service = new PortableUpdates(Http);
        var cancel = UI.Button("取消下載", () => { });
        cancel.IsEnabled = false;
        var ready = UI.Button("顯示下載檔案", () => { });
        ready.IsEnabled = false;
        string? downloaded = null;
        ready.Click += (_, _) =>
        {
            if (downloaded != null)
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{downloaded}\"") { UseShellExecute = true });
        };
        Button? check = null;
        var download = UI.Button("下載更新", () => { }, primary: true);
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
                download.IsEnabled = update != null;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                message.Text = "無法檢查更新，請稍後重試或開啟版本頁。";
            }
        }, controller);
        download.Click += async (_, _) =>
        {
            if (update is not { } selected) return;
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = selected.FileName, DefaultExt = ".zip", Filter = "ZIP 檔案|*.zip" };
            if (dialog.ShowDialog(window) != true) return;
            using var cancellation = new CancellationTokenSource();
            void Cancel(object sender, RoutedEventArgs e) => cancellation.Cancel();
            void OnClosed(object? sender, EventArgs e) => cancellation.Cancel();
            cancel.Click += Cancel;
            window.Closed += OnClosed;
            check.IsEnabled = download.IsEnabled = ready.IsEnabled = false;
            cancel.IsEnabled = true;
            bool downloading = true;
            message.Text = "正在下載更新…";
            try
            {
                await service.DownloadAsync(selected, dialog.FileName,
                    new Progress<double>(p => { if (downloading) message.Text = $"正在下載更新… {p:F0}%"; }), cancellation.Token);
                downloaded = dialog.FileName;
                message.Text = "下載完成，SHA-256 驗證通過。請解壓縮到新資料夾並執行裡面的啟動程式。";
            }
            catch (OperationCanceledException)
            {
                message.Text = cancellation.IsCancellationRequested ? "已取消下載。" : "下載逾時，請重試。";
            }
            catch (InvalidDataException e) { message.Text = e.Message; }
            catch (Exception e) when (e is IOException or HttpRequestException or UnauthorizedAccessException)
            {
                message.Text = "下載未完成，請確認網路及儲存位置後重試。";
            }
            finally
            {
                downloading = false;
                cancel.Click -= Cancel;
                window.Closed -= OnClosed;
                cancel.IsEnabled = false;
                check.IsEnabled = download.IsEnabled = true;
                ready.IsEnabled = downloaded != null;
            }
        };
        var releasePage = UI.Button("開啟版本頁", () =>
            Process.Start(new ProcessStartInfo(PortableUpdates.ReleasePage) { UseShellExecute = true }));
        return UI.Group("軟體更新", UI.Row("目前版本", "", UI.Text($"v{version.ToString(3)}")), message,
            UI.Actions(check, download, cancel), UI.Actions(ready, releasePage));
    }
}
