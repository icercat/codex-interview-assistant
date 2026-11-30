using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
namespace InterviewAssistant.Desktop.Benchmark;
public sealed record WhisperArtifact(string ModelId, string Precision, string FileName, long Bytes, string Sha256);
public sealed record WhisperArtifactManifest(string Revision, string Source, List<WhisperArtifact> Artifacts);
public static class WhisperArtifacts
{
    private static readonly WhisperArtifactManifest Manifest = Load();
    public static IReadOnlyList<WhisperArtifact> All => Manifest.Artifacts;
    public static string Revision => Manifest.Revision;
    private static readonly ConcurrentDictionary<string, (long Length, DateTime Modified, WhisperArtifact? Artifact)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static WhisperArtifactManifest Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("WhisperModelArtifacts.json") ?? throw new InvalidOperationException("Missing model manifest");
        return JsonSerializer.Deserialize<WhisperArtifactManifest>(stream)!;
    }
    public static WhisperArtifact? Match(long bytes, string sha256, string? modelId = null) => All.FirstOrDefault(a => a.Bytes == bytes && a.Sha256.Equals(sha256, StringComparison.OrdinalIgnoreCase) && (modelId == null || a.ModelId == modelId));
    public static WhisperArtifact? Inspect(string path, string? modelId = null)
    {
        try
        {
            var info = new FileInfo(path); if (!info.Exists || !All.Any(a => a.Bytes == info.Length)) return null;
            var fullPath = info.FullName;
            if (!Cache.TryGetValue(fullPath, out var cached) || cached.Length != info.Length || cached.Modified != info.LastWriteTimeUtc)
            {
                using var stream = File.OpenRead(fullPath); cached = (info.Length, info.LastWriteTimeUtc, Match(info.Length, Convert.ToHexString(SHA256.HashData(stream)))); Cache[fullPath] = cached;
            }
            return modelId == null || cached.Artifact?.ModelId == modelId ? cached.Artifact : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
