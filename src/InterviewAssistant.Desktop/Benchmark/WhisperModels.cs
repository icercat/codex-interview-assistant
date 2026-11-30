using System.Net.Http;
using System.Text.Json;
namespace InterviewAssistant.Desktop.Benchmark;
public sealed record WhisperModel(string Id, string Name, long ApproximateBytes)
{
    public string FileName => "ggml-" + Id + ".bin";
    public string Url => "https://huggingface.co/ggerganov/whisper.cpp/resolve/" + WhisperArtifacts.Revision + "/" + FileName;
}
public static class WhisperModels
{
    public static IReadOnlyList<WhisperModel> All { get; } = [new("tiny", "Tiny", 75_000_000), new("base", "Base", 142_000_000), new("small", "Small", 466_000_000), new("medium", "Medium", 1_530_000_000), new("large-v3-turbo", "Large V3 Turbo", 1_620_000_000), new("large-v3", "Large V3", 3_100_000_000)];
    public static WhisperModel Get(string id) => All.FirstOrDefault(m => m.Id == id) ?? throw new ArgumentException("未知的 Whisper 模型。");
    public static string PathFor(string root, string id) => Path.Combine(root, "models", Get(id).FileName);
    public static bool IsValid(string path, string? modelId = null) => WhisperArtifacts.Inspect(path, modelId) != null;
    public static string Description(string root, string id)
    {
        var path = PathFor(root, id); var artifact = WhisperArtifacts.Inspect(path, id); if (artifact == null) return "尚未準備／完整性驗證未通過";
        var meta = path + ".json";
        if (File.Exists(meta))
        { try { var label = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(meta)); if (label?.TryGetValue("source", out var source) == true) return $"已驗證 {artifact.Precision} · " + Path.GetFileName(source); } catch (Exception e) when (e is JsonException or IOException) { } }
        return $"已驗證 {artifact.Precision} · SHA256 {artifact.Sha256[..8]}";
    }
    public static async Task DownloadAsync(string root, string id, Action<string> progress, CancellationToken token)
    {
        var model = Get(id); var path = PathFor(root, id); if (WhisperArtifacts.Inspect(path, id)?.Precision == "f16") return;
        var expected = WhisperArtifacts.All.Single(a => a.ModelId == id && a.Precision == "f16");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); var partial = path + "." + Guid.NewGuid().ToString("N") + ".partial";
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(20));
        try
        {
            using var response = await http.GetAsync(model.Url, HttpCompletionOption.ResponseHeadersRead, deadline.Token); response.EnsureSuccessStatusCode();
            var length = response.Content.Headers.ContentLength; long total = 0; var watch = System.Diagnostics.Stopwatch.StartNew();
            await using (var input = await response.Content.ReadAsStreamAsync(deadline.Token))
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                var buffer = new byte[131072]; int read;
                while ((read = await input.ReadAsync(buffer, deadline.Token)) > 0)
                {
                    total += read; if (total > 4_000_000_000L) throw new InvalidDataException("模型檔案超過允許大小。");
                    await output.WriteAsync(buffer.AsMemory(0, read), deadline.Token);
                    if (watch.ElapsedMilliseconds > 400) { progress($"下載 {model.Name}：{total / 1_000_000d:0} MB" + (length.HasValue ? $" / {length.Value / 1_000_000d:0} MB" : "")); watch.Restart(); }
                }
            }
            token.ThrowIfCancellationRequested();
            if (total != expected.Bytes || (length.HasValue && total != length.Value) || WhisperArtifacts.Inspect(partial, id)?.Sha256 != expected.Sha256) throw new InvalidDataException("模型大小或 SHA256 不符，下載未通過完整性驗證，請重試。");
            File.Move(partial, path, true); if (File.Exists(path + ".json")) File.Delete(path + ".json");
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }
    public static async Task ImportAsync(string root, string id, string source, CancellationToken token)
    {
        if (!IsValid(source, id)) throw new InvalidDataException("模型未通過完整性／家族驗證。請匯入此模型家族的官方 GGML f16／q5／q8 檔案；自訂或截斷權重不受支援。");
        var path = PathFor(root, id); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (Path.GetFullPath(path).Equals(Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) return;
        var partial = path + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            await using (var input = File.OpenRead(source)) await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true)) await input.CopyToAsync(output, token);
            token.ThrowIfCancellationRequested(); if (!IsValid(partial, id)) throw new InvalidDataException("複製後的模型驗證失敗。"); File.Move(partial, path, true);
            await File.WriteAllTextAsync(path + ".json", JsonSerializer.Serialize(new Dictionary<string, string> { ["source"] = Path.GetFileName(source) }), token);
        } finally { if (File.Exists(partial)) File.Delete(partial); }
    }
}
