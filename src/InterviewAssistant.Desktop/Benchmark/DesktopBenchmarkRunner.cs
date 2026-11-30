using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using InterviewAssistant.Core.Benchmark;
namespace InterviewAssistant.Desktop.Benchmark;
public sealed class DesktopBenchmarkRunner(string endpoint, string key, int gpuDevice, Action<string> progress) : IBenchmarkTargetRunner
{
    public async Task<BenchmarkResult> RunAsync(BenchmarkTarget target, BenchmarkAudio audio, int repeats, CancellationToken token)
    {
        progress($"測試 {target.Model} · {target.Backend}…");
        var before = await BenchmarkHardware.GpuSnapshotAsync(token);
        var result = target.Backend == "Cloud" ? await CloudAsync(target, audio, repeats, token) : await LocalAsync(target, audio, repeats, token);
        result.EnvironmentBefore = before; result.EnvironmentAfter = await BenchmarkHardware.GpuSnapshotAsync(token); return result;
    }
    private async Task<BenchmarkResult> CloudAsync(BenchmarkTarget target, BenchmarkAudio audio, int repeats, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("雲端測試需要先在『聽寫』儲存此端點的 API 金鑰。");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(5) };
        var transcriber = new GroqTranscriber(http, TimeSpan.FromMinutes(5), maxAttempts: 1);
        var settings = new AppSettings { ApiBaseUrl = endpoint, SpeechModel = target.Model, SpeechLanguage = audio.Language };
        var bytes = await File.ReadAllBytesAsync(audio.PreparedPath, token);
        var result = new BenchmarkResult { Status = "成功", RuntimeInfo = new Uri(endpoint).Host + "; 包含上傳／服務處理／下載；不重試，雲端伺服器冷啟動狀態未知" };
        for (var i = 0; i < repeats; i++)
        {
            token.ThrowIfCancellationRequested(); var timer = Stopwatch.StartNew(); var text = await transcriber.TranscribeAsync(bytes, settings, key, token); timer.Stop();
            result.Milliseconds.Add(timer.Elapsed.TotalMilliseconds); result.Transcript = text;
            if (i == 0) result.FirstMs = timer.Elapsed.TotalMilliseconds;
            if (string.IsNullOrWhiteSpace(text)) result.Status = "無文字";
        }
        return result;
    }
    private async Task<BenchmarkResult> LocalAsync(BenchmarkTarget target, BenchmarkAudio audio, int repeats, CancellationToken token)
    {
        if (!WhisperModels.IsValid(target.ModelPath)) throw new InvalidOperationException("本機模型尚未準備，請先下載或匯入。");
        var folder = Path.GetDirectoryName(audio.PreparedPath)!; var stem = Guid.NewGuid().ToString("N"); var requestPath = Path.Combine(folder, stem + ".request.json"); var outputPath = Path.Combine(folder, stem + ".result.json");
        try
        {
            await File.WriteAllTextAsync(requestPath, JsonSerializer.Serialize(new NativeBenchmarkRequest(target, audio.PreparedPath, audio.Language, repeats, gpuDevice)), token);
            var start = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("無法定位本機測試程序。")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "--benchmark-worker", requestPath, outputPath }) start.ArgumentList.Add(arg);
            var timings = new BenchmarkProcessTimings();
            using var process = Process.Start(start) ?? throw new InvalidOperationException("本機測試程序無法啟動。");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(10));
            using var cancel = deadline.Token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } });
            var output = DrainAsync(process.StandardOutput, deadline.Token, line => { if (line == "benchmark-worker-ready") timings.MarkReady(); if (line == "benchmark-first-complete") timings.MarkFirstComplete(); });
            var error = DrainAsync(process.StandardError, deadline.Token, _ => { });
            try { await process.WaitForExitAsync(deadline.Token); await Task.WhenAll(output, error); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new TimeoutException("本機模型測試超過十分鐘，已終止背景程序。"); }
            finally
            {
                if (!process.HasExited) { try { process.Kill(true); await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException) { } }
                await Task.WhenAll(output, error);
            }
            if (!File.Exists(outputPath)) throw new InvalidOperationException($"本機 {target.Backend} 程序未完成（代碼 {process.ExitCode}）。請檢查模型、驅動與執行環境。");
            var result = JsonSerializer.Deserialize<BenchmarkResult>(await File.ReadAllTextAsync(outputPath, token)) ?? throw new InvalidDataException("本機測試結果格式無效。");
            if (result.Status == "成功" && timings.FirstMs <= 0) throw new InvalidOperationException("本機測試缺少首次推論完成計時。");
            result.FirstMs = timings.FirstMs;
            if (process.ExitCode != 0 && result.Status != "失敗") throw new InvalidOperationException("本機測試程序異常結束。");
            return result;
        }
        finally { if (File.Exists(requestPath)) File.Delete(requestPath); if (File.Exists(outputPath)) File.Delete(outputPath); }
    }
    private static async Task DrainAsync(StreamReader reader, CancellationToken token, Action<string> line)
    { try { while (await reader.ReadLineAsync(token) is { } text) line(text); } catch (OperationCanceledException) { } }
}
