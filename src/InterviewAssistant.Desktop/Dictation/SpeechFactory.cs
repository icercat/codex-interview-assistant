using System.Net.Http;
using InterviewAssistant.Desktop.Benchmark;

namespace InterviewAssistant.Desktop.Dictation;

internal static class SpeechFactory
{
    internal static SpeechRoute Create(AppSettings settings, string modelRoot, HttpClient http, string key)
    {
        var primary = settings.SpeechProvider;
        var fallback = settings.SpeechFallback == primary ? null : settings.SpeechFallback;
        if (!Enum.IsDefined(primary) || (fallback is { } secondary && !Enum.IsDefined(secondary)))
            throw new SpeechApiException("請在「聽寫」選擇有效的提供商與後援。");
        if (primary == SpeechProvider.Groq || fallback == SpeechProvider.Groq)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new SpeechApiException("Groq 已設為提供商或後援，請在「聽寫」儲存語音 API 金鑰。");
            _ = EndpointPolicy.TranscriptionUrl(settings.ApiBaseUrl);
        }
        string? modelPath = null;
        if (primary != SpeechProvider.Groq || fallback is SpeechProvider.CpuLocal or SpeechProvider.VulkanLocal)
        {
            modelPath = WhisperModels.PathFor(modelRoot, settings.LocalSpeechModel);
            if (!File.Exists(modelPath) && (fallback is null || primary == SpeechProvider.Groq))
                throw new SpeechApiException("請在「聽寫」下載或匯入選定的本機模型。");
        }
        var idle = settings.LocalModelIdleMinutes == 0 ? (TimeSpan?)null
            : TimeSpan.FromMinutes(Math.Clamp(settings.LocalModelIdleMinutes, 1, 30));
        ISpeechTranscriber Build(SpeechProvider provider) => provider == SpeechProvider.Groq
            ? new CloudSpeech(new GroqTranscriber(http), settings, key)
            : new LocalWhisper(modelPath!, settings.LocalSpeechModel, provider, settings.SpeechLanguage,
                Math.Clamp(settings.LocalSpeechThreads, 1, 64), idle);
        return new(primary, Build(primary), fallback, fallback is { } value ? Build(value) : null);
    }

    private sealed class CloudSpeech(GroqTranscriber groq, AppSettings settings, string key) : ISpeechTranscriber
    {
        public Task<string> TranscribeAsync(byte[] wav, CancellationToken token) => groq.TranscribeAsync(wav, settings, key, token);
        public void Dispose() { }
    }
}
