using System.Text.Json;
using InterviewAssistant.Desktop.Platform;
namespace InterviewAssistant.Desktop;
public static class SmokeCheck
{
    public static async Task RunAsync(Controller c, string[] args)
    {
        var report = new Dictionary<string, object>();
        try
        {
            report["renderDevices"] = AudioCapture.Devices(false).Select(d => d.Name).ToArray();
            report["microphones"] = AudioCapture.Devices(true).Select(d => d.Name).ToArray();
            c.Secrets.Save("https://example.invalid/v1", "test-only-key");
            report["dpapiRoundTrip"] = c.Secrets.Load("https://example.invalid/v1") == "test-only-key";
            report["endpointIsolation"] = c.Secrets.Load("https://different.invalid/v1") == "";
            c.Secrets.Remove("https://example.invalid/v1");
            var guardEnabled = true; using var guard = new ProcessCaptureGuard(() => guardEnabled, error => report["captureGuardError"] = error);
            var window = new Window { Title = "面試助手驗證", Width = 320, Height = 180, Content = new TextBlock { Text = "擷取排除驗證" } }; window.Show();
            report["captureExclusion"] = CaptureProtection.Apply(window, true); report["captureRestore"] = CaptureProtection.Apply(window, false);
            var second = new Window { Title = "附屬視窗驗證", Width = 200, Height = 120 }; second.Show();
            guardEnabled = true; report["captureAllStatus"] = guard.ApplyAll();
            report["secondaryWindowExcluded"] = CaptureProtection.IsExcluded(new System.Windows.Interop.WindowInteropHelper(second).Handle);
            var popupChild = new Border { Width = 160, Height = 60, Background = Brushes.Black };
            var popup = new Popup { Child = popupChild, IsOpen = true };
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            guard.ApplyAll();
            report["popupExcluded"] = System.Windows.PresentationSource.FromVisual(popupChild) is System.Windows.Interop.HwndSource popupSource && CaptureProtection.IsExcluded(popupSource.Handle);
            popup.IsOpen = false; guardEnabled = false; guard.ApplyAll();
            report["secondaryWindowRestored"] = !CaptureProtection.IsExcluded(new System.Windows.Interop.WindowInteropHelper(second).Handle);
            second.Close(); window.Close();
            await c.CheckCodexAsync(); report["codexLogin"] = c.CodexStatus;
            if (args.Contains("--codex"))
            {
                await c.AskAsync("面試問題：請解釋 REST API 是什麼，回答不超過五十字。");
                report["codexAnswer"] = c.Answer; report["codexStatus"] = c.Status;
            }
            if (args.Contains("--audio-probe"))
            {
                using var audio = new AudioCapture(); long samples = 0; double peak = 0;
                audio.Start(false, c.Settings.AudioDeviceId, chunk => { Interlocked.Add(ref samples, chunk.Length); var value = chunk.Select(x => (double)Math.Abs(x)).DefaultIfEmpty().Max(); lock (report) peak = Math.Max(peak, value); }, error => { lock (report) report["audioError"] = error; });
                await Task.Delay(TimeSpan.FromSeconds(30)); audio.Stop();
                report["loopbackSamples16k"] = samples; report["loopbackPeak"] = peak;
                report["loopbackSignalDetected"] = samples > 16000 && peak > 0.005;
            }
            if (args.Contains("--image-probe"))
            {
                var image = Path.Combine(c.Store.Root, "image-test.png");
                using (var bitmap = new System.Drawing.Bitmap(640, 180))
                {
                    using var drawing = System.Drawing.Graphics.FromImage(bitmap); drawing.Clear(System.Drawing.Color.White);
                    using var font = new System.Drawing.Font("Arial", 28);
                    drawing.DrawString("What is 2 + 2?", font, System.Drawing.Brushes.Black, 25, 55); bitmap.Save(image, System.Drawing.Imaging.ImageFormat.Png);
                }
                try { await c.AskAsync("請回答圖片中的題目。", image); report["imageAnswer"] = c.Answer; report["imageStatus"] = c.Status; }
                finally { File.Delete(image); }
            }
        }
        catch (Exception e) { report["error"] = e.ToString(); }
        await File.WriteAllTextAsync(Path.Combine(c.Store.Root, "smoke-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }
}
