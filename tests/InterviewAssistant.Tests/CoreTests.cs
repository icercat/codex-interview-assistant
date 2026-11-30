using InterviewAssistant.Core;
using Xunit;

namespace InterviewAssistant.Tests;

public class CoreTests
{
    [Fact] public void SilenceProducesNoSegments()
    {
        var s = new AudioSegmenter();
        Assert.Empty(s.Push(new float[16000 * 12]));
        Assert.Null(s.Flush());
    }
    [Fact] public void SpeechIsReleasedAfterSilence()
    {
        var s = new AudioSegmenter();
        var chunks = s.Push(Enumerable.Repeat(0.2f, 16000).Concat(new float[16000]).ToArray());
        Assert.Single(chunks);
        Assert.Contains(chunks[0], x => x == 0.2f);
    }
    [Fact] public void ContinuousSpeechHasBoundedSegments()
    {
        var s = new AudioSegmenter(maxSeconds: 4);
        var chunks = s.Push(Enumerable.Repeat(0.2f, 16000 * 13).ToArray());
        Assert.True(chunks.Count >= 3);
        Assert.All(chunks, x => Assert.InRange(x.Length, 1, 64000));
    }
    [Fact] public void WavHasCorrectHeaderAndPcmLength()
    {
        var wav = WavEncoder.Encode([0f, 1f, -1f]);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(16000, BitConverter.ToInt32(wav, 24));
        Assert.Equal(6, BitConverter.ToInt32(wav, 40));
    }
    [Fact] public void PromptBoundsUntrustedInputAndUsesRecentHistory()
    {
        var settings = new AppSettings { Resume = new string('r', 50000) };
        var turns = Enumerable.Range(0, 50).Select(i => new TurnRecord { Question = $"question-{i}", Answer = new string('a', 10000) }).ToList();
        var prompt = PromptBuilder.Build(settings, turns, "Tell me about yourself");
        Assert.Contains("question-49", prompt);
        Assert.DoesNotContain("question-0<", prompt);
        Assert.Contains("不得虛構", prompt);
        Assert.True(prompt.Length < 40000);
    }
    [Fact] public async Task StoreRoundTripsAndDeletesSession()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try {
            var store = new LocalStore(root);
            var session = new SessionRecord { Company = "Acme", Turns = [new() { Question = "Q", Answer = "A" }] };
            await store.SaveSessionAsync(session);
            Assert.Equal("Acme", (await store.LoadSessionsAsync()).Single().Company);
            store.DeleteSession(session.Id);
            Assert.Empty(await store.LoadSessionsAsync());
        } finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [Fact] public void CodexParserReturnsOnlyAssistantMessages()
    {
        Assert.Equal("回答", CodexProtocol.ReadAssistantMessage("{\"type\":\"item.completed\",\"item\":{\"type\":\"agent_message\",\"text\":\"回答\"}}"));
        Assert.Null(CodexProtocol.ReadAssistantMessage("{\"type\":\"item.completed\",\"item\":{\"type\":\"command_execution\",\"text\":\"secret\"}}"));
    }
    [Theory]
    [InlineData("http://example.com", false)]
    [InlineData("https://api.groq.com/openai/v1", true)]
    [InlineData("https://user:pass@example.com", false)]
    [InlineData("https://api.groq.com/?key=secret", false)]
    public void EndpointValidationRejectsUnsafeUrls(string url, bool expected) => Assert.Equal(expected, EndpointPolicy.IsValid(url));
    [Fact] public void EndpointBindingNormalizesOnlyEquivalentUrls()
    {
        Assert.Equal(EndpointPolicy.Normalize("https://API.GROQ.COM/openai/v1/"), EndpointPolicy.Normalize("https://api.groq.com/openai/v1"));
        Assert.NotEqual(EndpointPolicy.Normalize("https://api.groq.com/openai/v1"), EndpointPolicy.Normalize("https://other.example/openai/v1"));
    }
}
