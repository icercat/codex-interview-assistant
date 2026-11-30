using System.Text.Json;
using InterviewAssistant.Desktop.Benchmark;
using InterviewAssistant.Desktop.Platform;
using NAudio.Wave;

namespace InterviewAssistant.Desktop.Dictation;

internal static class DictationSmoke
{
    internal static async Task<int> RunAsync(string modelPath, string outputPath)
    {
        var report = new Dictionary<string, object>();
        var code = 0;
        try
        {
            var audio = Controller.ConnectionSample();
            report["MeetingRetention"] = await CheckMeetingRetentionAsync(modelPath, outputPath, audio);
            foreach (var provider in new[] { SpeechProvider.CpuLocal, SpeechProvider.VulkanLocal })
            {
                var worker = new LocalWhisper(modelPath, "tiny", provider, "en", 6, null);
                int pid;
                using (worker)
                {
                    using var route = new SpeechRoute(provider, worker);
                    var first = await route.TranscribeAsync(audio, default);
                    pid = worker.WorkerId ?? throw new InvalidOperationException("Worker did not stay loaded");
                    await Task.Delay(750);
                    var second = await route.TranscribeAsync(audio, default);
                    if (worker.WorkerId != pid || first.Provider != provider || second.Provider != provider ||
                        first.Text != second.Text || !first.Text.Contains("successful", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"{provider.Label()} failed transcription or reuse: {first.Text} / {second.Text}");
                    report[provider.Label()] = new { Transcript = first.Text, SameWorker = true };
                }
                RequireExited(pid);
            }
            using (var idle = new LocalWhisper(modelPath, "tiny", SpeechProvider.CpuLocal, "en", 6, TimeSpan.FromMilliseconds(300)))
            {
                await idle.TranscribeAsync(audio, default);
                var pid = idle.WorkerId ?? throw new InvalidOperationException("Idle worker did not start");
                for (var attempt = 0; attempt < 50 && idle.WorkerId != null; attempt++) await Task.Delay(100);
                RequireExited(pid);
                var second = await idle.TranscribeAsync(audio, default);
                if (idle.WorkerId is null || idle.WorkerId == pid || !second.Contains("successful", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Idle worker did not reload");
                report["IdleReleasedAndReloaded"] = true;
            }
            using (var idle = new LocalWhisper(modelPath, "tiny", SpeechProvider.CpuLocal, "en", 6, TimeSpan.FromMinutes(1)))
            {
                if (idle.CanUnloadIdleModel || idle.UnloadIdleModel()) throw new InvalidOperationException("An unloaded model was marked idle");
                await idle.TranscribeAsync(audio, default);
                var pid = idle.WorkerId ?? throw new InvalidOperationException("No idle worker to unload");
                if (!idle.ModelMemoryStatus.Contains("後卸載", StringComparison.Ordinal) || !idle.CanUnloadIdleModel || !idle.UnloadIdleModel())
                    throw new InvalidOperationException("Idle countdown or immediate unload failed");
                RequireExited(pid);
                var text = await idle.TranscribeAsync(audio, default);
                if (idle.WorkerId == pid || !text.Contains("successful", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Worker did not reload after manual unload");
                report["IdleCountdownAndManualUnload"] = true;
            }
            using (var route = new SpeechRoute(SpeechProvider.VulkanLocal,
                new LocalWhisper(modelPath + ".missing", "tiny", SpeechProvider.VulkanLocal, "en", 6, null),
                SpeechProvider.CpuLocal, new LocalWhisper(modelPath, "tiny", SpeechProvider.CpuLocal, "en", 6, null)))
            {
                var result = await route.TranscribeAsync(audio, default);
                if (result.Provider != SpeechProvider.CpuLocal || result.PrimaryError == null ||
                    !result.Text.Contains("successful", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Real local fallback failed");
                report["LocalFallback"] = result;
            }
            var codex = CodexService.FindExecutable();
            var models = await new CodexService().ListModelsAsync(codex, default);
            if (models.Count == 0) throw new InvalidOperationException("No Codex model choices");
            report["CodexModels"] = models.Count;
            report["CodexPathIsAbsolute"] = Path.IsPathFullyQualified(codex);
        }
        catch (Exception e) { report["Error"] = e.ToString(); code = 1; }
        await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return code;
    }

    private static async Task<object> CheckMeetingRetentionAsync(string modelPath, string outputPath, byte[] audio)
    {
        var root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath))!, "meeting-" + Guid.NewGuid().ToString("N"));
        var capture = new SampleCapture();
        var worker = new LocalWhisper(modelPath, "tiny", SpeechProvider.CpuLocal, "en", 6, null);
        using var controller = new Controller(root, capture, _ => new(SpeechProvider.CpuLocal, worker));
        controller.Settings.SpeechProvider = SpeechProvider.CpuLocal;
        controller.Settings.LocalModelIdleMinutes = 0;
        using var wave = new WaveFileReader(new MemoryStream(audio));
        var samples = new float[(int)wave.SampleCount + 16000];
        wave.ToSampleProvider().Read(samples, 0, (int)wave.SampleCount);
        await controller.StartListeningAsync();
        capture.Feed(samples);
        await controller.StopListeningAsync();
        var pid = worker.WorkerId ?? throw new InvalidOperationException("Pause unloaded the meeting model");
        if (!controller.ModelMemoryStatus.Contains("CPU.Local · 已載入 RAM", StringComparison.Ordinal))
            throw new InvalidOperationException("Model status did not reflect resident RAM");
        var first = controller.Session.Transcript;
        await controller.StartListeningAsync();
        capture.Feed(samples);
        await controller.StopListeningAsync();
        if (worker.WorkerId != pid || !first.Contains("successful", StringComparison.OrdinalIgnoreCase) ||
            controller.Session.Transcript != first + "\n" + first)
            throw new InvalidOperationException("Resume did not reuse the meeting model or preserve its transcript");
        await controller.EndMeetingAsync();
        RequireExited(pid);
        if (controller.Session.Transcript != first + "\n" + first || controller.IsMeetingActive ||
            !controller.ModelMemoryStatus.Contains("未載入", StringComparison.Ordinal))
            throw new InvalidOperationException("Ending the meeting did not preserve the transcript");
        return new { SameWorkerAfterPause = true, UnloadedAfterEnd = true, TranscriptPreserved = true };
    }

    private sealed class SampleCapture : IAudioCapture
    {
        private Action<float[]>? callback;
        public void Start(bool microphone, string deviceId, Action<float[]> samples, Action<string> stopped) => callback = samples;
        public void Stop() => callback = null;
        public void Feed(float[] samples) => (callback ?? throw new InvalidOperationException("Capture is paused"))(samples);
    }

    private static void RequireExited(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            if (!process.HasExited) throw new InvalidOperationException($"Worker {pid} was not released");
        }
        catch (ArgumentException) { }
    }
}
