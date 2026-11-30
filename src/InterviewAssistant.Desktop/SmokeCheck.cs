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
            var window = new Window { Title = "面試助手驗證", Width = 320, Height = 180, Content = new TextBlock { Text = "擷取排除驗證" } }; window.Show();
            report["captureExclusion"] = CaptureProtection.Apply(window, true); report["captureRestore"] = CaptureProtection.Apply(window, false); window.Close();
            await c.CheckCodexAsync(); report["codexLogin"] = c.CodexStatus;
            if (args.Contains("--codex"))
            {
                await c.AskAsync("這是連線測試。請只回答四個字：連線成功");
                report["codexAnswer"] = c.Answer; report["codexStatus"] = c.Status;
            }
        }
        catch (Exception e) { report["error"] = e.ToString(); }
        await File.WriteAllTextAsync(Path.Combine(c.Store.Root, "smoke-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }
}
