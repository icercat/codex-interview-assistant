using System.Diagnostics;
using System.Runtime.InteropServices;

return Launch(args);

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
