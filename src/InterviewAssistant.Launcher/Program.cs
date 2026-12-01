using System.Diagnostics;
using System.Runtime.InteropServices;
using InterviewAssistant.Core;

if (args.Length == 3 && args[0] == "--apply-update") return ApplyUpdate(args);
return Launch(args);

static int ApplyUpdate(string[] args)
{
    var stage = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    try
    {
        if (!int.TryParse(args[1], out var pid) || !long.TryParse(args[2], out var ticks))
            throw new InvalidDataException("更新程序參數有誤。");
        try
        {
            using var previous = Process.GetProcessById(pid);
            if (previous.StartTime.ToUniversalTime().Ticks == ticks && !previous.WaitForExit(35_000))
                throw new IOException("目前版本尚未關閉，請關閉後重試。");
        }
        catch (ArgumentException) { /* The old process already exited. */ }
        var root = Path.GetDirectoryName(stage)!;
        PortableInstall.Apply(stage, () =>
        {
            var app = Path.Combine(root, "app");
            using var restarted = Process.Start(new ProcessStartInfo(Path.Combine(app, PortableInstall.ExecutableName))
            {
                WorkingDirectory = app, UseShellExecute = false
            }) ?? throw new IOException("新版無法重新開啟。");
            if (restarted.WaitForExit(2000))
                throw new IOException("新版啟動後立即結束。");
        });
        return 0;
    }
    catch (Exception e)
    {
        MessageBox(IntPtr.Zero, "更新未完成：" + e.Message + "\n請重新開啟程式。若無法啟動，可在更新暫存資料夾內找回備份。", "Codex 面試助手", 0x10);
        return 1;
    }
}

static int Launch(string[] args)
{
    try
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "app");
        var start = new ProcessStartInfo(Path.Combine(folder, "CodexInterviewAssistant.exe"))
        {
            WorkingDirectory = folder,
            UseShellExecute = false
        };
        foreach (var argument in args) start.ArgumentList.Add(argument);
        using var app = Process.Start(start) ?? throw new InvalidOperationException();
        if (args.Length == 0) return 0;
        app.WaitForExit();
        return app.ExitCode;
    }
    catch
    {
        MessageBox(IntPtr.Zero, "無法啟動。請先解壓完整 ZIP，並將 app 資料夾與啟動程式放在一起。", "Codex 面試助手", 0x10);
        return 1;
    }
}

[DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode)]
static extern int MessageBox(IntPtr window, string text, string title, uint type);
