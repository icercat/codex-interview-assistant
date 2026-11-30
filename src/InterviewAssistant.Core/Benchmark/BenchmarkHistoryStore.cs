using System.Diagnostics;
using System.Text.Json;
namespace InterviewAssistant.Core.Benchmark;
public sealed class BenchmarkHistoryStore(string root)
{
    private string PathForHistory => Path.Combine(root, "history.json");
    private async Task<FileStream> LockAsync()
    {
        Directory.CreateDirectory(root); var clock = Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(Path.Combine(root, "history.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (clock.Elapsed < TimeSpan.FromSeconds(5)) { await Task.Delay(25).ConfigureAwait(false); }
        }
    }
    private async Task<List<BenchmarkSuite>> ReadAsync() => File.Exists(PathForHistory) ? JsonSerializer.Deserialize<List<BenchmarkSuite>>(await File.ReadAllTextAsync(PathForHistory).ConfigureAwait(false)) ?? [] : [];
    public async Task<List<BenchmarkSuite>> LoadAsync()
    {
        using var held = await LockAsync().ConfigureAwait(false);
        return (await ReadAsync().ConfigureAwait(false)).OrderByDescending(s => s.CreatedAt).Take(50).ToList();
    }
    public async Task<List<BenchmarkSuite>> SaveAsync(BenchmarkSuite suite)
    {
        using var held = await LockAsync().ConfigureAwait(false);
        var all = await ReadAsync().ConfigureAwait(false); all.RemoveAll(s => s.Id == suite.Id); all.Add(suite);
        all = all.OrderByDescending(s => s.CreatedAt).Take(50).ToList(); var temp = PathForHistory + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true })).ConfigureAwait(false); File.Move(temp, PathForHistory, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return all;
    }
}
