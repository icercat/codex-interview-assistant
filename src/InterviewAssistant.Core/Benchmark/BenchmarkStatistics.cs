namespace InterviewAssistant.Core.Benchmark;
public sealed record BenchmarkStatistics(double MedianMs, double MinMs, double MaxMs, double RealTimeFactor, double RealtimeSpeed)
{
    public static BenchmarkStatistics From(IEnumerable<double> samples, double audioSeconds)
    {
        if (!double.IsFinite(audioSeconds) || audioSeconds <= 0) throw new ArgumentException("音訊長度必須大於零。");
        var sorted = samples.Order().ToArray();
        if (sorted.Length == 0 || sorted.Any(x => !double.IsFinite(x) || x <= 0)) throw new ArgumentException("計時結果必須是有效的正數。");
        var median = sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
        var factor = median / 1000 / audioSeconds;
        return new(median, sorted[0], sorted[^1], factor, 1 / factor);
    }
}
