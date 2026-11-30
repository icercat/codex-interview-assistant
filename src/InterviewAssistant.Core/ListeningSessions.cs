using System.Threading.Channels;
namespace InterviewAssistant.Core;
public sealed class ListeningSession
{
    internal readonly CancellationTokenSource Source = new();
    public CancellationToken Token { get; }
    public Channel<float[]> Queue { get; } = Channel.CreateBounded<float[]>(new BoundedChannelOptions(3) { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait });
    public AudioSegmenter Segmenter { get; }
    public object Gate { get; } = new();
    public Task? Worker { get; set; }
    public System.Diagnostics.Stopwatch Clock { get; } = System.Diagnostics.Stopwatch.StartNew();
    internal ListeningSession(int maxSeconds) { Token = Source.Token; Segmenter = new(maxSeconds); }
    internal void Cancel() { if (!Source.IsCancellationRequested) Source.Cancel(); Queue.Writer.TryComplete(); Clock.Stop(); }
}
public sealed class ListeningSessions
{
    public ListeningSession? Current { get; private set; }
    public ListeningSession Start(int maxSeconds) { Clear(); return Current = new(maxSeconds); }
    public bool IsCurrent(ListeningSession run) => ReferenceEquals(Current, run) && !run.Token.IsCancellationRequested;
    public bool Finish(ListeningSession run) { var current = ReferenceEquals(Current, run); run.Cancel(); if (current) Current = null; return current; }
    public void Clear() { var run = Current; Current = null; run?.Cancel(); }
}
