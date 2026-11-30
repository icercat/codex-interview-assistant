using System.Diagnostics;
using System.Text;
using System.Text.Json;
using InterviewAssistant.Desktop.Benchmark;
using NAudio.Wave;
using Whisper.net;
using Whisper.net.LibraryLoader;
using Whisper.net.Logger;

namespace InterviewAssistant.Desktop.Dictation;

public sealed class LocalWhisper(string modelPath, string modelId, SpeechProvider provider, string language,
    int threads, TimeSpan? idleRetention) : ISpeechTranscriber
{
    private readonly SemaphoreSlim serial = new(1);
    private readonly object gate = new();
    private Process? worker;
    private Timer? timer;
    private long expiresAt;
    private bool disposed;
    private bool loaded;
    internal int? WorkerId { get { lock (gate) return worker is { HasExited: false } process ? process.Id : null; } }
    public string ModelMemoryStatus
    {
        get
        {
            lock (gate)
            {
                var state = worker is not { HasExited: false } ? "未載入" : !loaded ? "載入中…" :
                    provider == SpeechProvider.CpuLocal ? "已載入 RAM" : "已載入 GPU（Vulkan）";
                if (loaded && worker is { HasExited: false } && expiresAt != 0)
                {
                    var remaining = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((expiresAt - Environment.TickCount64) / 1000.0)));
                    state += $" · {remaining:mm\\:ss} 後卸載";
                }
                return $"{provider.Label()} · {state}";
            }
        }
    }

    public bool CanUnloadIdleModel { get { lock (gate) return expiresAt != 0 && worker is { HasExited: false }; } }

    public bool UnloadIdleModel()
    {
        lock (gate)
        {
            if (expiresAt == 0 || worker is not { HasExited: false }) return false;
            timer?.Change(Timeout.Infinite, Timeout.Infinite);
            StopWorker();
            return true;
        }
    }

    public async Task<string> TranscribeAsync(byte[] wav, CancellationToken token)
    {
        if (wav.Length is < 44 or > 1_000_000) throw new SpeechApiException("本機聽寫音訊片段大小無效。");
        await serial.WaitAsync(token).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            Process process;
            StreamWriter input;
            StreamReader output;
            lock (gate)
            {
                deadline.Token.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(disposed, this);
                expiresAt = 0;
                timer?.Change(Timeout.Infinite, Timeout.Infinite);
                if (worker == null || worker.HasExited)
                {
                    StopWorker();
                    worker = StartWorker();
                }
                process = worker;
                input = process.StandardInput;
                output = process.StandardOutput;
            }

            using var cancel = deadline.Token.Register(() => { lock (gate) { if (ReferenceEquals(worker, process)) StopWorker(); } });
            await input.WriteLineAsync(Convert.ToBase64String(wav).AsMemory(), deadline.Token).ConfigureAwait(false);
            await input.FlushAsync(deadline.Token).ConfigureAwait(false);
            while (await output.ReadLineAsync(deadline.Token).ConfigureAwait(false) is { } line)
            {
                if (!line.StartsWith(WhisperWorker.Prefix, StringComparison.Ordinal)) continue;
                var response = JsonSerializer.Deserialize<WhisperWorker.Reply>(line[WhisperWorker.Prefix.Length..])
                    ?? throw new InvalidDataException("本機聽寫回應格式錯誤。");
                if (response.Error != null) throw new SpeechApiException(response.Error);
                deadline.Token.ThrowIfCancellationRequested();
                lock (gate)
                {
                    if (!disposed && ReferenceEquals(worker, process))
                    {
                        loaded = true;
                        if (idleRetention is { } idle)
                        {
                            expiresAt = Environment.TickCount64 + (long)idle.TotalMilliseconds;
                            timer ??= new Timer(_ => UnloadWhenIdle());
                            timer.Change(idle, Timeout.InfiniteTimeSpan);
                        }
                    }
                }
                return response.Text ?? "";
            }
            throw new SpeechApiException($"{provider.Label()} 推論程序已結束，請檢查模型與驅動程式。");
        }
        catch (Exception error)
        {
            lock (gate) StopWorker();
            token.ThrowIfCancellationRequested();
            if (deadline.IsCancellationRequested) throw new SpeechApiException($"{provider.Label()} 回應逾時，已結束推論程序。");
            if (error is SpeechApiException) throw;
            throw new SpeechApiException($"{provider.Label()} 無法轉錄：{error.Message}");
        }
        finally { serial.Release(); }
    }

    private Process StartWorker()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("找不到本機聽寫執行檔。");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "--local-speech-worker", modelPath, modelId, provider.ToString(), language, threads.ToString(System.Globalization.CultureInfo.InvariantCulture) }
        };
        var process = Process.Start(start) ?? throw new InvalidOperationException("無法啟動本機聽寫。");
        try { process.BeginErrorReadLine(); return process; }
        catch { EndProcess(process); throw; }
    }

    private void UnloadWhenIdle()
    {
        lock (gate)
        {
            if (disposed || expiresAt == 0) return;
            var remaining = expiresAt - Environment.TickCount64;
            if (remaining > 0) timer!.Change(TimeSpan.FromMilliseconds(remaining), Timeout.InfiniteTimeSpan);
            else StopWorker();
        }
    }

    private void StopWorker()
    {
        expiresAt = 0;
        loaded = false;
        if (worker is not { } process) return;
        worker = null;
        EndProcess(process);
    }

    private static void EndProcess(Process process)
    {
        try { if (!process.HasExited) { process.Kill(); process.WaitForExit(1000); } }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        finally { process.Dispose(); }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            timer?.Dispose();
            StopWorker();
        }
    }
}

internal static class WhisperWorker
{
    internal const string Prefix = "dictation:";
    internal sealed record Reply(string? Text, string? Error);

    internal static async Task<int> RunAsync(string[] args)
    {
        using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        try
        {
            var line = await input.ReadLineAsync().ConfigureAwait(false);
            if (line == null) return 0;
            var modelPath = args[1];
            if (!int.TryParse(args[5], out var threads) || threads is < 1 or > 64 ||
                !Enum.TryParse<SpeechProvider>(args[3], out var provider) || provider is not (SpeechProvider.CpuLocal or SpeechProvider.VulkanLocal))
                throw new SpeechApiException("本機聽寫參數無效。");
            if (!WhisperModels.IsValid(modelPath, args[2]))
                throw new SpeechApiException("本機模型尚未通過驗證，請到「聽寫」下載或匯入模型。");

            var gpu = provider == SpeechProvider.VulkanLocal;
            int gpuActive = 0;
            using var logger = LogProvider.AddLogger((_, message) =>
            {
                if (message?.Contains("using Vulkan", StringComparison.OrdinalIgnoreCase) == true)
                    Interlocked.Exchange(ref gpuActive, 1);
            });
            RuntimeOptions.RuntimeLibraryOrder = gpu ? [RuntimeLibrary.Vulkan] : [RuntimeLibrary.Cpu];
            using var factory = WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions { UseGpu = gpu });
            using var processor = factory.CreateBuilder().WithLanguage(string.IsNullOrWhiteSpace(args[4]) ? "auto" : args[4])
                .WithThreads(threads).WithNoContext().WithTemperature(0).Build();
            if (RuntimeOptions.LoadedLibrary != (gpu ? RuntimeLibrary.Vulkan : RuntimeLibrary.Cpu))
                throw new SpeechApiException("Whisper 未載入選定的運算後端。");
            do
            {
                if (line.Length > 1_333_336) throw new SpeechApiException("本機聽寫音訊片段過大。");
                using var wave = new WaveFileReader(new MemoryStream(Convert.FromBase64String(line)));
                if (wave.WaveFormat.SampleRate != 16000 || wave.WaveFormat.Channels != 1 || wave.WaveFormat.BitsPerSample != 16)
                    throw new SpeechApiException("本機聽寫需使用 16 kHz 單聲道 PCM WAV。");
                var samples = new float[(int)wave.SampleCount];
                var read = wave.ToSampleProvider().Read(samples, 0, samples.Length);
                var text = new StringBuilder();
                await foreach (var segment in processor.ProcessAsync(samples.AsMemory(0, read)).ConfigureAwait(false))
                    text.Append(segment.Text);
                if (gpu && Volatile.Read(ref gpuActive) == 0) throw new SpeechApiException("Whisper 未實際啟用 Vulkan GPU。");
                await output.WriteLineAsync(Prefix + JsonSerializer.Serialize(new Reply(text.ToString().Trim(), null))).ConfigureAwait(false);
            } while ((line = await input.ReadLineAsync().ConfigureAwait(false)) != null);
            return 0;
        }
        catch (Exception e)
        {
            try { await output.WriteLineAsync(Prefix + JsonSerializer.Serialize(new Reply(null, e.Message))).ConfigureAwait(false); }
            catch (IOException) { }
            return 2;
        }
    }
}
