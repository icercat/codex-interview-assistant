using System.Text.Json.Serialization;
namespace InterviewAssistant.Core.Benchmark;
public sealed record BenchmarkAudio(string Name, string Sha256, double Seconds, string PreparedPath, string Language);
public sealed record BenchmarkTarget(string Id, string Model, string Backend, string ModelPath = "", int Threads = 6);
public sealed class BenchmarkResult
{
    public string TargetId { get; set; } = "";
    public string Status { get; set; } = "";
    public string Model { get; set; } = "";
    public string Backend { get; set; } = "";
    public int Threads { get; set; }
    public string Transcript { get; set; } = "";
    public string Error { get; set; } = "";
    public double SetupMs { get; set; }
    public double FirstMs { get; set; }
    public List<double> Milliseconds { get; set; } = [];
    public string RuntimeInfo { get; set; } = "";
    public string EnvironmentBefore { get; set; } = "";
    public string EnvironmentAfter { get; set; } = "";
    [JsonIgnore] public double? MedianMs => Milliseconds.Count > 0 && Milliseconds.All(x => double.IsFinite(x) && x > 0) ? BenchmarkStatistics.From(Milliseconds, 1).MedianMs : null;
}
public sealed class BenchmarkSuite
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public string AudioName { get; set; } = "";
    public string AudioSha256 { get; set; } = "";
    public double AudioSeconds { get; set; }
    public string Language { get; set; } = "";
    public string Scenario { get; set; } = "";
    public string Hardware { get; set; } = "";
    public int Repeats { get; set; }
    public List<BenchmarkResult> Results { get; set; } = [];
    public bool Cancelled { get; set; }
    public BenchmarkResult? Fastest() => Results.Where(x => x.Status == "成功" && !string.IsNullOrWhiteSpace(x.Transcript) && x.MedianMs.HasValue).OrderBy(x => x.MedianMs).FirstOrDefault();
    public override string ToString() => $"{CreatedAt:MM/dd HH:mm} · {Scenario} · {AudioName} · {Results.Count} 項";
}
public interface IBenchmarkTargetRunner
{
    Task<BenchmarkResult> RunAsync(BenchmarkTarget target, BenchmarkAudio audio, int repeats, CancellationToken token);
}
