using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace InterviewAssistant.Core;

public sealed record PortableUpdate(Version Version, string FileName, long Bytes, string Sha256);

public sealed class PortableUpdates(HttpClient http)
{
    public const string ReleasePage = "https://github.com/icercat/codex-interview-assistant/releases";
    private const string ReleasesApi = "https://api.github.com/repos/icercat/codex-interview-assistant/releases?per_page=30";
    private const long MaxZipBytes = 512L * 1024 * 1024;

    public async Task<PortableUpdate?> CheckAsync(Version current, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var request = CreateRequest(ReleasesApi);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var data = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(data, cancellationToken: timeout.Token).ConfigureAwait(false);
        var currentRelease = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
        PortableUpdate? newest = null;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (!release.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
                ReadString(release, "tag_name") is not { Length: > 1 } tag || tag[0] != 'v' ||
                !Version.TryParse(tag[1..], out var version) || version.Build < 0 || version.Revision != -1 ||
                tag != $"v{version}" || version <= (newest?.Version ?? currentRelease) ||
                !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) continue;
            var name = FileName(version);
            foreach (var asset in assets.EnumerateArray())
            {
                if (ReadString(asset, "name") != name || ReadString(asset, "state") != "uploaded" ||
                    ReadString(asset, "browser_download_url") != DownloadUrl(version) ||
                    !asset.TryGetProperty("size", out var size) || !size.TryGetInt64(out var bytes) ||
                    bytes is <= 0 or > MaxZipBytes ||
                    ReadString(asset, "digest") is not { Length: 71 } digest ||
                    !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest[7..].All(Uri.IsHexDigit)) continue;
                newest = new(version, name, bytes, digest[7..]);
                break;
            }
        }
        return newest;
    }

    public async Task DownloadAsync(PortableUpdate update, string path, IProgress<double>? progress, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        token = timeout.Token;
        var partial = path + "." + Guid.NewGuid().ToString("N") + ".partial";
        try
        {
            using var request = CreateRequest(DownloadUrl(update.Version));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long total = 0;
            await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                var buffer = new byte[131072];
                int count;
                int lastPercent = -1;
                while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
                {
                    total += count;
                    if (total > update.Bytes) throw new InvalidDataException("下載大小與 GitHub 公布的資料不符。");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    var percent = (int)(total * 100 / update.Bytes);
                    if (percent != lastPercent) { lastPercent = percent; progress?.Report(percent); }
                }
            }
            if (total != update.Bytes || !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), update.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("更新檔未通過 SHA-256 完整性驗證，請重新下載。");
            token.ThrowIfCancellationRequested();
            File.Move(partial, path, overwrite: true);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    private static HttpRequestMessage CreateRequest(string url)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("CodexInterviewAssistant");
        return request;
    }

    private static string? ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static string FileName(Version version) => $"CodexInterviewAssistant-{version}-win-x64.zip";
    private static string DownloadUrl(Version version) => $"{ReleasePage}/download/v{version}/{FileName(version)}";
}
