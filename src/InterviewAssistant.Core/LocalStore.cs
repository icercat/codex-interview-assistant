using System.Text.Json;
namespace InterviewAssistant.Core;
public sealed class LocalStore
{
    private readonly string root;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly HashSet<string> deletedSessions = [];
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public LocalStore(string root) { this.root = Path.GetFullPath(root); Directory.CreateDirectory(this.root); }
    public string Root => root;
    public async Task<AppSettings> LoadSettingsAsync()
    {
        var path = Path.Combine(root, "settings.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(await File.ReadAllTextAsync(path)) ?? new() : new();
    }
    public Task SaveSettingsAsync(AppSettings settings) => WriteAsync(Path.Combine(root, "settings.json"), settings);
    public Task SaveSessionAsync(SessionRecord session) => WriteAsync(SessionPath(session.Id), session, session.Id);
    public async Task<List<SessionRecord>> LoadSessionsAsync()
    {
        var list = new List<SessionRecord>();
        var folder = Path.Combine(root, "sessions");
        if (!Directory.Exists(folder)) return list;
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            try { var s = JsonSerializer.Deserialize<SessionRecord>(await File.ReadAllTextAsync(file)); if (s != null) list.Add(s); }
            catch (JsonException) { /* One damaged entry does not hide the remaining history. */ }
        }
        return list.OrderByDescending(s => s.StartedAt).ToList();
    }
    public void DeleteSession(string id) => DeleteSessionAsync(id).GetAwaiter().GetResult();
    public async Task DeleteSessionAsync(string id)
    {
        var path = SessionPath(id); await gate.WaitAsync().ConfigureAwait(false);
        try { File.Delete(path); deletedSessions.Add(id); } finally { gate.Release(); }
    }
    private string SessionPath(string id)
    {
        if (!Guid.TryParseExact(id, "N", out _)) throw new ArgumentException("紀錄識別碼無效。");
        return Path.Combine(root, "sessions", id + ".json");
    }
    private async Task WriteAsync<T>(string path, T value, string? sessionId = null)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        var temp = path + ".tmp";
        try { if (sessionId != null && deletedSessions.Contains(sessionId)) return; Directory.CreateDirectory(Path.GetDirectoryName(path)!); await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(value, JsonOptions)).ConfigureAwait(false); File.Move(temp, path, true); }
        finally { gate.Release(); }
    }
    public static string Export(SessionRecord session) => $"{session.Company} · {session.Position}\n{session.StartedAt:g}\n\n逐字稿\n{session.Transcript}\n\n" + string.Join("\n\n", session.Turns.Select(t => $"問題：{t.Question}\n\n{t.Answer}"));
}

