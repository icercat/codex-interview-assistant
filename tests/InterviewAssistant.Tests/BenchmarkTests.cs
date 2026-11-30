using InterviewAssistant.Core.Benchmark;
using Xunit;
namespace InterviewAssistant.Tests;
public class BenchmarkTests
{
    [Fact] public async Task IndependentHistoryWritersMergeTheirCompletedSuites()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            var a = new BenchmarkHistoryStore(root); var b = new BenchmarkHistoryStore(root);
            await Task.WhenAll(a.SaveAsync(new() { AudioName = "A" }), b.SaveAsync(new() { AudioName = "B" }));
            var saved = await a.LoadAsync(); Assert.Equal(2, saved.Count); Assert.Contains(saved, x => x.AudioName == "A"); Assert.Contains(saved, x => x.AudioName == "B");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [Fact] public void FirstLatencyIncludesWorkAfterReadyMarker()
    {
        var timing = new InterviewAssistant.Desktop.Benchmark.BenchmarkProcessTimings(); timing.MarkReady();
        Thread.Sleep(40); timing.MarkFirstComplete(); Assert.True(timing.FirstMs >= 35);
    }
    [Fact] public void StatisticsUseMedianAndCorrectRealtimeFactor()
    {
        var stats = BenchmarkStatistics.From([2000, 1000, 9000], 10);
        Assert.Equal(2000, stats.MedianMs); Assert.Equal(1000, stats.MinMs); Assert.Equal(9000, stats.MaxMs);
        Assert.Equal(.2, stats.RealTimeFactor, 6); Assert.Equal(5, stats.RealtimeSpeed, 6);
    }
    [Fact] public void EvenSampleCountUsesMeanOfMiddleTwo() => Assert.Equal(2500, BenchmarkStatistics.From([1000, 4000, 2000, 3000], 10).MedianMs);
    [Theory] [InlineData(0)] [InlineData(-1)] [InlineData(double.NaN)]
    public void InvalidDurationIsRejected(double seconds) => Assert.Throws<ArgumentException>(() => BenchmarkStatistics.From([1000], seconds));
    [Fact] public void MissingOrInvalidSamplesAreNotZeroSpeedResults()
    {
        Assert.Throws<ArgumentException>(() => BenchmarkStatistics.From([], 10));
        Assert.Throws<ArgumentException>(() => BenchmarkStatistics.From([double.NaN, -1, 0], 10));
    }
    [Fact] public void RankingExcludesFailuresAndEmptyTranscript()
    {
        var suite = new BenchmarkSuite { Results = [new() { Status = "失敗", Model = "failed", Milliseconds = [1] }, new() { Status = "成功", Model = "empty", Milliseconds = [1] }, new() { Status = "成功", Model = "valid", Transcript = "speech", Milliseconds = [100] }] };
        Assert.Equal("valid", suite.Fastest()!.Model);
    }
    private sealed class FakeRunner : IBenchmarkTargetRunner
    {
        public List<string> Hashes { get; } = [];
        public bool FailFirst { get; init; }
        public Task<BenchmarkResult> RunAsync(BenchmarkTarget target, BenchmarkAudio audio, int repeats, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Hashes.Add(audio.Sha256);
            if (FailFirst && Hashes.Count == 1) throw new InvalidOperationException("Unavailable model");
            return Task.FromResult(new BenchmarkResult { Model = target.Model, Status = "成功", Transcript = "test", Milliseconds = Enumerable.Repeat(100d, repeats).ToList() });
        }
    }
    [Fact] public async Task EveryTargetUsesSamePreparedAudioAndFailedTargetDoesNotStopSuite()
    {
        var runner = new FakeRunner { FailFirst = true };
        var audio = new BenchmarkAudio("sample.wav", "same-hash", 10, "test.wav", "en");
        var suite = await new BenchmarkRunner(runner).RunAsync(audio, [new("cpu", "tiny", "CPU"), new("cloud", "turbo", "Cloud")], 3, "Broadcast", "CPU=6", null, default);
        Assert.Equal(["same-hash", "same-hash"], runner.Hashes); Assert.Equal("失敗", suite.Results[0].Status); Assert.Equal("成功", suite.Results[1].Status); Assert.Equal("Broadcast", suite.Scenario);
    }
    [Fact] public async Task CancelledSuiteRetainsCompletedRows()
    {
        using var cts = new CancellationTokenSource();
        var suite = await new BenchmarkRunner(new FakeRunner()).RunAsync(new("x", "hash", 10, "x", "en"), [new("1", "tiny", "CPU"), new("2", "base", "CPU")], 1, "normal", "", _ => cts.Cancel(), cts.Token);
        Assert.True(suite.Cancelled); Assert.Contains(suite.Results, x => x.Status == "成功");
    }
    [Fact] public void CsvEscapesTranscriptAndIncludesNoAudioPath()
    {
        var suite = new BenchmarkSuite { AudioName = "clip.wav", AudioSeconds = 10, Results = [new() { Status = "成功", Model = "base", Transcript = "hello,\"world\"\nnext", Milliseconds = [1000] }] };
        var csv = BenchmarkExport.Csv(suite); Assert.Contains("\"hello,\"\"world\"\"\nnext\"", csv); Assert.DoesNotContain("PreparedPath", csv);
    }
}
