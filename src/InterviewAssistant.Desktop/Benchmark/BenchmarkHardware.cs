using System.Diagnostics;
using Microsoft.Win32;
namespace InterviewAssistant.Desktop.Benchmark;
public static class BenchmarkHardware
{
    public static string Cpu => Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "CPU")?.ToString()?.Trim() ?? "CPU";
    public static int DefaultThreads => Math.Clamp(Environment.ProcessorCount / 4, 2, 8);
    public static async Task<string> GpuSnapshotAsync(CancellationToken token = default)
    {
        try
        {
            var start = new ProcessStartInfo("nvidia-smi") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add("--query-gpu=name,utilization.gpu,memory.used,memory.total"); start.ArgumentList.Add("--format=csv,noheader");
            using var process = Process.Start(start) ?? throw new InvalidOperationException();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromSeconds(3));
            using var cancel = timeout.Token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } });
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token); var error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token); var text = await output; await error;
            return process.ExitCode == 0 && text.Length > 0 ? text.Trim()[..Math.Min(text.Trim().Length, 1000)] : "GPU 監測不可用";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return "GPU 監測不可用（不影響 CPU／雲端測試）"; }
    }
}
