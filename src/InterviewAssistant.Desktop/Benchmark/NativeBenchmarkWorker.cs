using System.Diagnostics;
using System.Text;
using System.Text.Json;
using InterviewAssistant.Core.Benchmark;
using Whisper.net;
using Whisper.net.LibraryLoader;
using Whisper.net.Logger;
namespace InterviewAssistant.Desktop.Benchmark;
public sealed record NativeBenchmarkRequest(BenchmarkTarget Target, string WavePath, string Language, int Repeats, int GpuDevice = 0);
public static class NativeBenchmarkWorker
{
    public static async Task<int> RunAsync(string requestPath, string outputPath)
    {
        BenchmarkResult result;
        try
        {
            if (new FileInfo(requestPath).Length > 65536) throw new InvalidDataException("本機測試參數過大。");
            var request = JsonSerializer.Deserialize<NativeBenchmarkRequest>(await File.ReadAllTextAsync(requestPath)) ?? throw new InvalidDataException("本機測試參數無效。");
            if (request.Repeats is < 1 or > 5 || request.Target.Threads is < 1 or > 64 || request.Target.Backend is not ("CPU" or "Vulkan")) throw new ArgumentException("本機測試參數不受支援。");
            if (!WhisperModels.IsValid(request.Target.ModelPath)) throw new InvalidDataException("本機模型尚未準備，請先下載或匯入 GGML 模型。");
            Console.WriteLine("benchmark-worker-ready"); Console.Out.Flush();
            var bytes = await File.ReadAllBytesAsync(request.WavePath);
            _ = BenchmarkAudioPreparation.FromWave(request.WavePath, "sample.wav", request.Language);
            var samples = new float[(bytes.Length - 44) / 2]; for (var i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, 44 + i * 2) / 32768f;
            var notes = new List<string>(); var noteGate = new object();
            using var logger = LogProvider.AddLogger((_, message) => { if (message != null && (message.TrimStart().StartsWith("ggml_vulkan:") || message.TrimStart().StartsWith("whisper_backend_init_gpu:") || message.TrimStart().StartsWith("whisper_init_with_params_no_state:"))) lock (noteGate) { if (notes.Count < 40) notes.Add(message.Trim()[..Math.Min(message.Trim().Length, 400)]); } });
            RuntimeOptions.RuntimeLibraryOrder = request.Target.Backend == "Vulkan" ? [RuntimeLibrary.Vulkan] : [RuntimeLibrary.Cpu];
            var setup = Stopwatch.StartNew();
            using var factory = WhisperFactory.FromPath(request.Target.ModelPath, new WhisperFactoryOptions { UseGpu = request.Target.Backend == "Vulkan", GpuDevice = request.GpuDevice });
            using var processor = factory.CreateBuilder().WithLanguage(string.IsNullOrWhiteSpace(request.Language) ? "auto" : request.Language).WithThreads(request.Target.Threads).WithNoContext().WithTemperature(0).Build();
            setup.Stop();

            var runtime = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
            if (!runtime.Equals(request.Target.Backend == "CPU" ? "Cpu" : "Vulkan", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("本機後端不符，已停止以避免錯誤比較。");
            var warmup = Stopwatch.StartNew(); await TranscribeAsync(processor, samples); warmup.Stop();
            Console.WriteLine("benchmark-first-complete"); Console.Out.Flush();
            if (request.Target.Backend == "Vulkan" && !notes.Any(n => n.Contains("using Vulkan", StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("Vulkan 未實際啟用 GPU 後端，已拒絕此測項。");
            result = new() { Status = "成功", Backend = request.Target.Backend, Model = request.Target.Model, SetupMs = setup.Elapsed.TotalMilliseconds, FirstMs = setup.Elapsed.TotalMilliseconds + warmup.Elapsed.TotalMilliseconds, Threads = request.Target.Threads };
            for (var i = 0; i < request.Repeats; i++)
            {
                var timer = Stopwatch.StartNew(); var text = await TranscribeAsync(processor, samples); timer.Stop();
                result.Milliseconds.Add(timer.Elapsed.TotalMilliseconds); result.Transcript = text;
                if (string.IsNullOrWhiteSpace(text)) result.Status = "無文字";
            }
            lock (noteGate) result.RuntimeInfo = runtime + "; " + WhisperFactory.GetRuntimeInfo() + "\n" + string.Join("\n", notes);
        }
        catch (Exception e) { result = new() { Status = "失敗", Error = e.Message }; }
        await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(result)); return result.Status == "失敗" ? 2 : 0;
    }
    private static async Task<string> TranscribeAsync(WhisperProcessor processor, float[] samples)
    {
        var text = new StringBuilder(); await foreach (var segment in processor.ProcessAsync(samples)) text.Append(segment.Text); return text.ToString().Trim();
    }
}
