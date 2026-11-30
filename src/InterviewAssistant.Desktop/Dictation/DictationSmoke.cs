using System.Text.Json;
using InterviewAssistant.Desktop.Benchmark;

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
