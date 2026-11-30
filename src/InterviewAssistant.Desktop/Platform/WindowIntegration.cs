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
    public static bool ApplyHandle(IntPtr handle, bool enabled)
    {
        var target = enabled ? 0x11u : 0u;
        return (!enabled || OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) && SetWindowDisplayAffinity(handle, target) && GetWindowDisplayAffinity(handle, out var actual) && actual == target;
    }
    public static bool IsExcluded(IntPtr handle) => GetWindowDisplayAffinity(handle, out var value) && value == 0x11;
}
/// <summary>Protects same-process top-level windows, including WPF popups and native file dialogs.</summary>
public sealed class ProcessCaptureGuard : IDisposable
{
    private delegate bool EnumCallback(IntPtr handle, IntPtr param);
    private delegate void EventCallback(IntPtr hook, uint ev, IntPtr handle, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, IntPtr param);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr handle, int command);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, EventCallback callback, uint processId, uint threadId, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    private readonly EventCallback callback;
    private readonly Func<bool> enabled;
    private readonly Action<string> failed;
    private readonly IntPtr hook;
    private readonly uint process = (uint)Environment.ProcessId;
    private readonly HashSet<IntPtr> failures = [];
    private readonly List<IntPtr> hidden = [];
    public ProcessCaptureGuard(Func<bool> enabled, Action<string> failed)
    {
        this.enabled = enabled; this.failed = failed; callback = OnEvent;
        hook = SetWinEventHook(0x8001, 0x8002, IntPtr.Zero, callback, process, 0, 0);
    }
    private List<IntPtr> Windows()
    {
        var handles = new List<IntPtr>(); EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var owner); if (owner == process && IsWindowVisible(h)) handles.Add(h); return true; }, IntPtr.Zero); return handles;
    }
    private void OnEvent(IntPtr eventHook, uint ev, IntPtr handle, int objectId, int childId, uint thread, uint time)
    {
        if (objectId != 0 || childId != 0 || handle == IntPtr.Zero) return;
        if (ev == 0x8001) { failures.Remove(handle); return; }
        GetWindowThreadProcessId(handle, out var owner);
        if (owner == process && IsWindowVisible(handle) && !CaptureProtection.ApplyHandle(handle, enabled()))
        { failures.Add(handle); failed("部分視窗的擷取排除未能啟用，請先收起視窗並確認共享端。"); }
    }
    public string ApplyAll()
    {
        failures.Clear(); foreach (var handle in Windows()) if (!CaptureProtection.ApplyHandle(handle, enabled())) failures.Add(handle);
        if (hook == IntPtr.Zero) return "附屬視窗監控未啟用，請先確認共享端";
        return failures.Count > 0 ? "部分視窗擷取排除失敗・請確認共享端" : enabled() ? "全部程式視窗已設定擷取排除・通話端待確認" : "共享隱藏已關閉";
    }
    public void ToggleVisibility()
    {
        if (hidden.Count > 0) { foreach (var h in hidden) if (IsWindow(h)) ShowWindow(h, 5); hidden.Clear(); }
        else { hidden.AddRange(Windows()); foreach (var h in hidden) ShowWindow(h, 0); }
    }
    public void Dispose() { if (hook != IntPtr.Zero) UnhookWinEvent(hook); }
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
