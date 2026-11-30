using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using InterviewAssistant.Core;
using Xunit;

namespace InterviewAssistant.Tests;

public class UpdateTests
{
    [Fact]
    public async Task FindsHighestNewerPublishedVersionWithVerifiedWindowsZip()
    {
        byte[] zip = [1, 2, 3];
        using var client = new HttpClient(new TestHandler(zip));
        var updates = new PortableUpdates(client);
        var update = Assert.IsType<PortableUpdate>(await updates.CheckAsync(new Version(0, 3, 1), default));
        Assert.Equal(new Version(0, 10, 0), update.Version);
        Assert.Null(await updates.CheckAsync(new Version(0, 10, 0), default));
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip");
        try
        {
            await updates.DownloadAsync(update, path, null, default);
            Assert.Equal(zip, await File.ReadAllBytesAsync(path));
            zip[0]++;
            await Assert.ThrowsAsync<InvalidDataException>(() => updates.DownloadAsync(update, path, null, default));
            Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(path));
        }
        finally { File.Delete(path); }
    }

    private sealed class TestHandler(byte[] data) : HttpMessageHandler
    {
        private readonly string digest = Convert.ToHexString(SHA256.HashData(data));
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var tag = request.RequestUri!.Host;
            var content = tag == "api.github.com"
                ? (HttpContent)new StringContent("[" + string.Join(",", Release("9.0.0", "true"), Release("0.4.0", "false"), Release("0.10.0", "false")) + "]")
                : new ByteArrayContent(data);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }

        private string Release(string version, string draft)
        {
            var name = $"CodexInterviewAssistant-{version}-win-x64.zip";
            return $$"""
            {"tag_name":"v{{version}}","draft":{{draft}},"assets":[{"name":"{{name}}","state":"uploaded","size":3,"digest":"sha256:{{digest}}","browser_download_url":"https://github.com/icercat/codex-interview-assistant/releases/download/v{{version}}/{{name}}"}]}
            """;
        }
    }
}
