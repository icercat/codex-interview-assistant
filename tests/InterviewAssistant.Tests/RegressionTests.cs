using System.Net;
using System.Net.Http;
using InterviewAssistant.Core;
using Xunit;
namespace InterviewAssistant.Tests;
public class RegressionTests
{
    [Fact] public void FinishingOldListeningRunNeverCancelsNewRun()
    {
        var sessions = new ListeningSessions();
        var old = sessions.Start(8); sessions.Clear(); var current = sessions.Start(8);
        Assert.False(sessions.Finish(old));
        Assert.True(sessions.IsCurrent(current)); Assert.False(current.Token.IsCancellationRequested);
        sessions.Clear();
    }
    [Fact] public void ClearedRunCannotDeliverLateTranscript()
    {
        var sessions = new ListeningSessions(); var run = sessions.Start(8); sessions.Clear();
        Assert.False(sessions.IsCurrent(run)); Assert.True(run.Token.IsCancellationRequested);
    }
    private sealed class StallStream : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => 0; public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) { await Task.Delay(Timeout.Infinite, cancellationToken); return 0; }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException(); public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
    private sealed class HeadersOnlyHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallStream()) });
    }
    [Fact] public async Task ResponseBodyDeadlineIsReportedAsTimeoutRatherThanSilentCancellation()
    {
        var client = new GroqTranscriber(new HttpClient(new HeadersOnlyHandler()), TimeSpan.FromMilliseconds(80));
        using var fallback = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        var error = await Assert.ThrowsAsync<SpeechApiException>(() => client.TranscribeAsync([1], new(), "test-key", fallback.Token));
        Assert.Contains("逾時", error.Message);
    }
    [Fact] public async Task DeletedSessionCannotBeResurrectedByPendingSave()
    {
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        try
        {
            var store = new LocalStore(root); var session = new SessionRecord { Company = "Deleted" };
            await store.SaveSessionAsync(session); await store.DeleteSessionAsync(session.Id); await store.SaveSessionAsync(session);
            Assert.Empty(await store.LoadSessionsAsync());
        } finally { Directory.Delete(root, true); }
    }
}

