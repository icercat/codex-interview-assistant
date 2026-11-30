using System.Net;
using System.Net.Http;
using System.Text;
using InterviewAssistant.Core;
using Xunit;

namespace InterviewAssistant.Tests;
public class GroqTests
{
    [Fact] public async Task BenchmarkNeverRetriesRateLimitedRequest()
    {
        var handler = new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)));
        await Assert.ThrowsAsync<SpeechApiException>(() => new GroqTranscriber(new HttpClient(handler), maxAttempts: 1).TranscribeAsync([1], new(), "key", default));
        Assert.Equal(1, handler.Calls);
    }
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) { Calls++; token.ThrowIfCancellationRequested(); return respond(request); }
    }
    [Fact] public async Task SendsMultipartModelLanguageAndReturnsTranscript()
    {
        var handler = new Handler(async request => {
            Assert.Equal("https://api.groq.com/openai/v1/audio/transcriptions", request.RequestUri!.ToString());
            Assert.Equal("Bearer test-only-key", request.Headers.Authorization!.ToString());
            var body = await request.Content!.ReadAsStringAsync();
            Assert.Contains("whisper-large-v3-turbo", body); Assert.Contains("zh", body); Assert.Contains("audio.wav", body);
            return new(HttpStatusCode.OK) { Content = new StringContent("{\"text\":\"你好\"}", Encoding.UTF8, "application/json") };
        });
        var client = new GroqTranscriber(new HttpClient(handler));
        Assert.Equal("你好", await client.TranscribeAsync(WavEncoder.Encode(new float[1600]), new AppSettings { SpeechLanguage = "zh" }, "test-only-key", default));
    }
    [Fact] public async Task UnauthorizedDoesNotRetryOrExposeKey()
    {
        var handler = new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("sensitive response") }));
        var error = await Assert.ThrowsAsync<SpeechApiException>(() => new GroqTranscriber(new HttpClient(handler)).TranscribeAsync([1], new(), "private-test-key", default));
        Assert.Equal(1, handler.Calls); Assert.Contains("金鑰", error.Message); Assert.DoesNotContain("private-test-key", error.Message);
    }
    [Fact] public async Task MissingKeyMakesNoRequest()
    {
        var handler = new Handler(_ => throw new InvalidOperationException());
        await Assert.ThrowsAsync<SpeechApiException>(() => new GroqTranscriber(new HttpClient(handler)).TranscribeAsync([1], new(), "", default));
        Assert.Equal(0, handler.Calls);
    }
    [Fact] public async Task CancelledOperationMakesNoRequest()
    {
        var handler = new Handler(_ => throw new InvalidOperationException());
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new GroqTranscriber(new HttpClient(handler)).TranscribeAsync([1], new(), "key", cts.Token));
    }
    [Fact] public async Task RateLimitRetryIsBounded()
    {
        var handler = new Handler(_ => { var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests); response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero); return Task.FromResult(response); });
        await Assert.ThrowsAsync<SpeechApiException>(() => new GroqTranscriber(new HttpClient(handler)).TranscribeAsync([1], new(), "key", default));
        Assert.Equal(2, handler.Calls);
    }
    [Fact] public void CodexArgumentsNeverEnableShellOrPersistSession()
    {
        var info = CodexService.CreateStartInfo("codex.exe", Path.GetTempPath(), null);
        Assert.False(info.UseShellExecute); Assert.True(info.RedirectStandardInput);
        Assert.Contains("--ignore-user-config", info.ArgumentList); Assert.Contains("--ephemeral", info.ArgumentList);
        Assert.Contains("read-only", info.ArgumentList); Assert.Contains("shell_tool", info.ArgumentList);
        Assert.DoesNotContain("--dangerously-bypass-approvals-and-sandbox", info.ArgumentList);
    }
}
