using InterviewAssistant.Core.Benchmark;
using System.Text.Json;
namespace InterviewAssistant.Desktop.Benchmark;
public static class BenchmarkSmoke
{
    public static async Task IntegrationAsync(string modelPath, string outputPath)
    {
        var root = Path.Combine(Path.GetDirectoryName(outputPath)!, "integration-" + Guid.NewGuid().ToString("N"));
        using var controller = new Controller(root);
        try
        {
            await controller.InitializeAsync(); var b = controller.Benchmarks;
            await b.PrepareModelAsync("tiny", modelPath);
            var p = b.Preferences; p.Models = ["tiny"]; p.Cpu = p.Gpu = true; p.CloudTurbo = p.CloudLarge = false; p.Language = "en"; p.Threads = 6; p.Repeats = 3;
            controller.Settings.ApiBaseUrl = "invalid-cloud-configuration";
            var run = b.RunAsync();
            await controller.StartListeningAsync(true); var listeningBlocked = !controller.IsListening;
            await controller.AskAsync("This must not invoke Codex"); var answerBlocked = !controller.IsAnswering;
            await run;
            var suite = b.Current ?? throw new InvalidOperationException("No benchmark suite");
            using var reloaded = new Controller(root); await reloaded.InitializeAsync();
            var page = new Views.BenchmarkPage(controller) { Width = 800 };
            page.Measure(new Size(800, double.PositiveInfinity)); page.Arrange(new Rect(new Point(), page.DesiredSize)); page.UpdateLayout();
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap(800, (int)Math.Ceiling(page.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(page);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
            using (var stream = File.Create(Path.ChangeExtension(outputPath, ".png"))) png.Save(stream);
            p.Gpu = false; p.Threads = 1; p.Repeats = 5;
            var cancelling = b.RunAsync(); await Task.Delay(250); b.Cancel(); await cancelling.WaitAsync(TimeSpan.FromSeconds(5));
            var cancelled = b.Current?.Cancelled;
            var closingWindow = new Views.SettingsWindow(controller); var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); closingWindow.Closed += (_, _) => closed.TrySetResult();
            p.Gpu = true; p.Threads = 6;
            var firstCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void TrackFirst() { if (b.Partial.Any(r => r.Status == "成功")) firstCompleted.TrySetResult(); }
            b.Changed += TrackFirst; var closingRun = b.RunAsync(); await firstCompleted.Task.WaitAsync(TimeSpan.FromSeconds(20)); await Task.Delay(100); closingWindow.Close(); await closed.Task.WaitAsync(TimeSpan.FromSeconds(5)); await closingRun; b.Changed -= TrackFirst;
            var closeWaitedForCleanup = !b.Busy && b.Current?.Cancelled == true;
            var completedRowsPreservedOnClose = b.Current?.Results.Any(r => r.Status == "成功") == true;
            var mismatchedImportRejected = false;
            try { await b.PrepareModelAsync("large-v3", modelPath); } catch (InvalidDataException) { mismatchedImportRejected = true; }
            await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(new { listeningBlocked, answerBlocked, reloadedHistory = reloaded.Benchmarks.History.Count, allSucceeded = suite.Results.Count == 2 && suite.Results.All(r => r.Status == "成功"), cancelled, closeWaitedForCleanup, completedRowsPreservedOnClose, mismatchedImportRejected, tempFiles = Directory.GetFiles(Path.Combine(root, "benchmark", "temp")).Length, suite }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(new { error = e.ToString() })); }
    }
    public static async Task RunAsync(string modelPath, string outputPath)
    {
        var folder = Path.Combine(Path.GetDirectoryName(outputPath)!, "temporary");
        BenchmarkAudio? audio = null;
        try
        {
            audio = await BenchmarkAudioPreparation.PrepareAsync(null, folder, "en", default);
            var targets = new[] { new BenchmarkTarget("tiny-cpu", "Tiny", "CPU", modelPath, 6), new BenchmarkTarget("tiny-vulkan", "Tiny", "Vulkan", modelPath, 6) };
            var runner = new DesktopBenchmarkRunner("https://api.groq.com/openai/v1", "", 0, _ => { });
            var suite = await new BenchmarkRunner(runner).RunAsync(audio, targets, 3, "開發驗證・目前實際系統負載（未控制 Broadcast）", BenchmarkHardware.Cpu, null, default);
            await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(suite, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { await File.WriteAllTextAsync(outputPath, JsonSerializer.Serialize(new { error = e.ToString() })); }
        finally { if (audio != null && File.Exists(audio.PreparedPath)) File.Delete(audio.PreparedPath); }
    }
}
