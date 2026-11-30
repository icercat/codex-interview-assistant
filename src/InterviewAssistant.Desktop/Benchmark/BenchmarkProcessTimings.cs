using System.Diagnostics;
namespace InterviewAssistant.Desktop.Benchmark;
public sealed class BenchmarkProcessTimings
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    public double ReadyMs { get; private set; }
    public double FirstMs { get; private set; }
    public void MarkReady() => ReadyMs = clock.Elapsed.TotalMilliseconds;
    public void MarkFirstComplete() => FirstMs = clock.Elapsed.TotalMilliseconds;
}
