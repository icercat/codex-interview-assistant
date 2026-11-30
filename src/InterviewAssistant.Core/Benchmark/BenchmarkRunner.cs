namespace InterviewAssistant.Core.Benchmark;
public sealed class BenchmarkRunner(IBenchmarkTargetRunner runner)
{
    public async Task<BenchmarkSuite> RunAsync(BenchmarkAudio audio, IReadOnlyList<BenchmarkTarget> targets, int repeats, string scenario, string hardware, Action<BenchmarkResult>? completed, CancellationToken token)
    {
        if (repeats < 1 || repeats > 5) throw new ArgumentOutOfRangeException(nameof(repeats));
        if (audio.Seconds <= 0 || !double.IsFinite(audio.Seconds)) throw new ArgumentException("音訊長度無效。");
        var suite = new BenchmarkSuite { AudioName = audio.Name, AudioSha256 = audio.Sha256, AudioSeconds = audio.Seconds, Language = audio.Language, Scenario = scenario, Hardware = hardware, Repeats = repeats };
        foreach (var target in targets)
        {
            if (token.IsCancellationRequested) { suite.Cancelled = true; break; }
            BenchmarkResult result;
            try
            {
                result = await runner.RunAsync(target, audio, repeats, token);
                if (result.Status == "成功" && string.IsNullOrWhiteSpace(result.Transcript)) result.Status = "無文字";
                if (result.Status == "成功") { _ = BenchmarkStatistics.From(result.Milliseconds, audio.Seconds); if (result.Milliseconds.Count != repeats) throw new InvalidOperationException("未完成指定的重複次數。"); }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { suite.Cancelled = true; result = new() { Status = "取消" }; }
            catch (Exception e) { result = new() { Status = "失敗", Error = e.Message[..Math.Min(e.Message.Length, 500)] }; }
            result.TargetId = target.Id; result.Model = target.Model; result.Backend = target.Backend; result.Threads = target.Threads;
            suite.Results.Add(result); completed?.Invoke(result);
            if (suite.Cancelled) break;
        }
        if (token.IsCancellationRequested) suite.Cancelled = true;
        return suite;
    }
}
