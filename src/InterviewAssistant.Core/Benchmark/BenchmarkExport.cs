using System.Globalization;
using System.Text;
namespace InterviewAssistant.Core.Benchmark;
public static class BenchmarkExport
{
    private static string Field(string? value)
    {
        value ??= "";
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
    private static string Number(double? value) => value?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
    public static string Csv(BenchmarkSuite suite)
    {
        var result = new StringBuilder("Time,Scenario,Audio,SHA256,Seconds,Model,Backend,Threads,Status,SetupMs,FirstMs,MedianMs,MinMs,MaxMs,RTF,RealtimeSpeed,Transcript,Error,Runtime,LoadBefore,LoadAfter\r\n");
        foreach (var row in suite.Results)
        {
            var stats = !row.MedianMs.HasValue ? null : BenchmarkStatistics.From(row.Milliseconds, suite.AudioSeconds);
            result.AppendLine(string.Join(",", new[] { suite.CreatedAt.ToString("O"), suite.Scenario, suite.AudioName, suite.AudioSha256, Number(suite.AudioSeconds), row.Model, row.Backend, row.Threads.ToString(CultureInfo.InvariantCulture), row.Status, Number(row.SetupMs), Number(row.FirstMs), Number(stats?.MedianMs), Number(stats?.MinMs), Number(stats?.MaxMs), Number(stats?.RealTimeFactor), Number(stats?.RealtimeSpeed), row.Transcript, row.Error, row.RuntimeInfo, row.EnvironmentBefore, row.EnvironmentAfter }.Select(Field)));
        }
        return result.ToString();
    }
}
