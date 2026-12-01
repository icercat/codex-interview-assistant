namespace InterviewAssistant.Core;

public sealed class AppSettings
{
    public string Company { get; set; } = "";
    public string Position { get; set; } = "";
    public string JobDescription { get; set; } = "";
    public string Resume { get; set; } = "";
    public string Instructions { get; set; } = "";
    public string AnswerLanguage { get; set; } = "繁體中文";
    public bool Concise { get; set; } = true;
    public string CodexPath { get; set; } = "";
    public string CodexModel { get; set; } = "";
    public bool UseCodexMemories { get; set; }
    public SpeechProvider SpeechProvider { get; set; } = SpeechProvider.Groq;
    public SpeechProvider? SpeechFallback { get; set; }
    public string LocalSpeechModel { get; set; } = "base";
    public int LocalModelIdleMinutes { get; set; } = 5;
    public int LocalSpeechThreads { get; set; } = Math.Clamp(Environment.ProcessorCount / 4, 1, 64);
    public string ApiBaseUrl { get; set; } = "https://api.groq.com/openai/v1";
    public string SpeechModel { get; set; } = "whisper-large-v3-turbo";
    public string SpeechLanguage { get; set; } = "";
    public string AudioDeviceId { get; set; } = "";
    public bool UseMicrophone { get; set; }
    public int ChunkSeconds { get; set; } = 8;
    public bool AutoAnswer { get; set; }
    public bool ExcludeFromCapture { get; set; } = true;
    public bool AlwaysOnTop { get; set; } = true;
    public bool HotkeysEnabled { get; set; } = true;
    public double OverlayOpacity { get; set; } = 1;
    public double FontSize { get; set; } = 14;
}

public sealed class TurnRecord
{
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";
}
public sealed class SessionRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.Now;
    public string Company { get; set; } = "";
    public string Position { get; set; } = "";
    public List<TurnRecord> Turns { get; set; } = [];
    public string Transcript { get; set; } = "";
    public double AudioSeconds { get; set; }
    public override string ToString() => $"{StartedAt:MM/dd HH:mm}  {(string.IsNullOrWhiteSpace(Company) ? "未命名面試" : Company)} · {Position}（{Turns.Count} 題）";
}

