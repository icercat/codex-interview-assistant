namespace InterviewAssistant.Core;

public enum SpeechProvider { Groq, CpuLocal, VulkanLocal }

public static class SpeechProviders
{
    public static string Label(this SpeechProvider provider) => provider switch
    {
        SpeechProvider.CpuLocal => "CPU.Local",
        SpeechProvider.VulkanLocal => "Vulkan.Local",
        _ => "Groq"
    };
}

public interface ISpeechTranscriber : IDisposable
{
    string? ModelMemoryStatus => null;
    bool CanUnloadIdleModel => false;
    bool UnloadIdleModel() => false;
    Task<string> TranscribeAsync(byte[] wav, CancellationToken token);
}

public sealed record SpeechResult(string Text, SpeechProvider Provider, string? PrimaryError = null);

public sealed class SpeechRoute(SpeechProvider primaryProvider, ISpeechTranscriber primary,
    SpeechProvider? fallbackProvider = null, ISpeechTranscriber? fallback = null) : IDisposable
{
    public string ModelMemoryStatus => string.Join("  /  ",
        new[] { primary.ModelMemoryStatus, fallback?.ModelMemoryStatus }.OfType<string>());
    public bool CanUnloadIdleModel => primary.CanUnloadIdleModel || fallback?.CanUnloadIdleModel == true;
    public bool UnloadIdleModel()
    {
        var first = primary.UnloadIdleModel();
        var second = fallback?.UnloadIdleModel() == true;
        return first || second;
    }
    public async Task<SpeechResult> TranscribeAsync(byte[] wav, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var text = await primary.TranscribeAsync(wav, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return new(text, primaryProvider);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            if (fallback is null || fallbackProvider is not SpeechProvider provider) throw;
            try
            {
                var text = await fallback.TranscribeAsync(wav, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return new(text, provider, error.Message);
            }
            catch (Exception second) when (second is not OperationCanceledException)
            {
                token.ThrowIfCancellationRequested();
                throw new SpeechApiException($"{primaryProvider.Label()} 失敗（{error.Message}）；後援 {provider.Label()} 也失敗（{second.Message}）。");
            }
        }
    }

    public void Dispose()
    {
        primary.Dispose();
        fallback?.Dispose();
    }
}
