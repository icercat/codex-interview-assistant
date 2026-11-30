using System.Runtime.InteropServices;
using System.Windows.Interop;
namespace InterviewAssistant.Desktop.Platform;
public static class CaptureProtection
{
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowDisplayAffinity(IntPtr window, out uint affinity);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    public static string Apply(Window window, bool enabled)
    {
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var dark = 1; _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        if (enabled && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) return "此 Windows 版本不支援共享隱藏";
        var target = enabled ? 0x11u : 0u;
        if (!SetWindowDisplayAffinity(handle, target) || !GetWindowDisplayAffinity(handle, out var actual) || actual != target) return "共享隱藏設定失敗（" + Marshal.GetLastWin32Error() + "）";
        return enabled ? "擷取排除已啟用・通話端待確認" : "共享隱藏已關閉";
    }
}
public sealed class GlobalHotkeys : IDisposable
{
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    private readonly HwndSource source;
    private readonly Action<int> callback;
    private readonly List<int> registered = [];
    public GlobalHotkeys(Window window, Action<int> callback)
    {
        this.callback = callback; source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!; source.AddHook(Hook);
    }
    public string Register(bool enabled)
    {
        foreach (var id in registered) _ = UnregisterHotKey(source.Handle, id); registered.Clear();
        if (!enabled) return "全域快捷鍵已停用";
        foreach (var (id, key) in new[] { (1, 0x48u), (2, 0x4Cu), (3, 0x41u) })
            if (RegisterHotKey(source.Handle, id, 0x4000 | 0x2 | 0x4, key)) registered.Add(id);
        return registered.Count == 3 ? "快捷鍵已就緒" : "部分快捷鍵被其他程式占用，可使用畫面按鈕";
    }
    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) { if (msg == 0x312) { callback(wParam.ToInt32()); handled = true; } return IntPtr.Zero; }
    public void Dispose() { foreach (var id in registered) _ = UnregisterHotKey(source.Handle, id); source.RemoveHook(Hook); }
}
