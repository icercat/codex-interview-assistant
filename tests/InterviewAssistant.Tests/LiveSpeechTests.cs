using InterviewAssistant.Core;
using Xunit;

namespace InterviewAssistant.Tests;

public class LiveSpeechTests
{
    [Fact]
    public async Task FailedPrimaryPassesSameAudioToFallbackAndReportsActualProvider()
    {
        byte[] audio = [1, 2, 3];
        using var speech = new SpeechRoute(SpeechProvider.VulkanLocal,
            new Engine((_, _) => throw new SpeechApiException("GPU unavailable")),
            SpeechProvider.CpuLocal, new Engine((wav, _) =>
            {
                Assert.Same(audio, wav);
                return Task.FromResult("hello");
            }));

        var result = await speech.TranscribeAsync(audio, default);
        Assert.Equal(SpeechProvider.CpuLocal, result.Provider);
        Assert.Equal("hello", result.Text);
        Assert.Contains("GPU unavailable", result.PrimaryError);
    }

    [Fact]
    public async Task CallerCancellationDoesNotSendAudioToFallback()
    {
        using var token = new CancellationTokenSource();
        using var speech = new SpeechRoute(SpeechProvider.CpuLocal, new Engine((_, _) =>
        {
            token.Cancel();
            throw new SpeechApiException("worker terminated");
        }), SpeechProvider.Groq, new Engine((_, _) => throw new Xunit.Sdk.XunitException("Cloud fallback ran")));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => speech.TranscribeAsync([1], token.Token));
    }

    [Fact]
    public void CodexPassesChosenModelAndLeavesDefaultAlone()
    {
        var args = CodexService.CreateStartInfo("codex.exe", Path.GetTempPath(), null, "example-model").ArgumentList.ToArray();
        Assert.Equal("example-model", args[Array.IndexOf(args, "--model") + 1]);
        Assert.DoesNotContain("--model", CodexService.CreateStartInfo("codex.exe", Path.GetTempPath(), null).ArgumentList);
    }

    [Fact]
    public void CodexCatalogOnlyShowsListedModels()
    {
        var models = CodexService.ParseModels("""
            {"models":[{"slug":"hidden","visibility":"hide"},{"slug":"visible","display_name":"Visible","visibility":"list"}]}
            """);
        Assert.Equal("visible", Assert.Single(models).Id);
    }

    private sealed class Engine(Func<byte[], CancellationToken, Task<string>> action) : ISpeechTranscriber
    {
        public Task<string> TranscribeAsync(byte[] wav, CancellationToken token) => action(wav, token);
        public void Dispose() { }
    }
}
