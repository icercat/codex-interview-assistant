using System.Text.Json;
using InterviewAssistant.Core.Benchmark;
namespace InterviewAssistant.Desktop.Benchmark;

public sealed class BenchmarkPreferences
{
    public List<string> Models { get; set; } = ["base"];
    public bool Cpu { get; set; } = true;
    public bool Gpu { get; set; }
    public bool CloudTurbo { get; set; } = true;
    public bool CloudLarge { get; set; } = true;
    public int Threads { get; set; } = BenchmarkHardware.DefaultThreads;
    public int Repeats { get; set; } = 3;
    public int GpuDevice { get; set; }
    public string Language { get; set; } = "";
    public string Scenario { get; set; } = "一般";
}

public sealed class BenchmarkController(Controller owner) : IDisposable
{
    public BenchmarkPreferences Preferences { get; private set; } = new();
    public List<BenchmarkSuite> History { get; private set; } = [];
    public BenchmarkSuite? Current { get; private set; }
    public List<BenchmarkResult> Partial { get; } = [];
    public bool Busy { get; private set; }
    public string Status { get; private set; } = "選擇模型與音訊後開始。GPU 預設關閉，為 NVIDIA Broadcast 保留資源。";
    public string? AudioPath { get; set; }
    public event Action? Changed;
    private CancellationTokenSource? cancellation;
    private TaskCompletionSource idle = CompletedIdle();
    private static TaskCompletionSource CompletedIdle() { var value = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); value.SetResult(); return value; }
    public async Task CancelAndWaitAsync() { cancellation?.Cancel(); await idle.Task; }
    private string Root => Path.Combine(owner.Store.Root, "benchmark");
    internal string ModelRoot => Root;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public string ModelStatus(string id) => WhisperModels.Description(Root, id);
    public async Task InitializeAsync()
    {
        try
        {
            Directory.CreateDirectory(Root);
            var path = Path.Combine(Root, "preferences.json");
            if (File.Exists(path)) Preferences = JsonSerializer.Deserialize<BenchmarkPreferences>(await File.ReadAllTextAsync(path)) ?? new();
            History = await new BenchmarkHistoryStore(Root).LoadAsync();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Status = "Benchmark 資料夾無法使用或資料無法載入；面試功能仍可使用。"; }
        Preferences.Threads = Math.Clamp(Preferences.Threads, 1, 64);
        if (Preferences.Repeats is not (1 or 3 or 5)) Preferences.Repeats = 3;
        Preferences.Models = (Preferences.Models ?? []).Where(id => WhisperModels.All.Any(m => m.Id == id)).Distinct().ToList();
        Current = History.FirstOrDefault();
    }
    private void Report(string value)
    {
        if (!Application.Current.Dispatcher.CheckAccess()) { _ = Application.Current.Dispatcher.InvokeAsync(() => Report(value)); return; }
        Status = value; owner.SetStatus(value); Changed?.Invoke();
    }
    private void Begin()
    {
        if (Busy) throw new InvalidOperationException("Benchmark 正在執行，請先取消或等待完成。");
        if (owner.IsListening || owner.IsStopping || owner.IsAnswering || owner.IsTestingSpeech) throw new InvalidOperationException("請先停止聆聽、聽寫測試與回答，再執行 Benchmark。");
        Busy = true; cancellation = new(); idle = new(TaskCreationOptions.RunContinuationsAsynchronously); Changed?.Invoke();
    }
    private void End() { cancellation?.Dispose(); cancellation = null; Busy = false; idle.TrySetResult(); Changed?.Invoke(); }
    public void Cancel() { cancellation?.Cancel(); Report("正在取消，保留已完成的測項…"); }
    public async Task PrepareModelAsync(string id, string? source)
    {
        Begin();
        try
        {
            Report("正在準備 " + WhisperModels.Get(id).Name + "…");
            if (source == null) await WhisperModels.DownloadAsync(Root, id, Report, cancellation!.Token);
            else await WhisperModels.ImportAsync(Root, id, source, cancellation!.Token);
            Report("模型已準備：" + WhisperModels.Get(id).Name);
        }
        catch (OperationCanceledException) { Report("已取消模型準備。"); }
        finally { End(); }
    }
    public async Task RunAsync()
    {
        Begin(); string? prepared = null;
        try
        {
            var token = cancellation!.Token;
            var p = JsonSerializer.Deserialize<BenchmarkPreferences>(JsonSerializer.Serialize(Preferences))!;
            await AtomicWriteAsync("preferences.json", p);
            var targets = new List<BenchmarkTarget>();
            foreach (var id in p.Models)
            {
                var model = WhisperModels.Get(id); var path = WhisperModels.PathFor(Root, id);
                var label = model.Name + " · " + ModelStatus(id);
                if (p.Cpu) targets.Add(new(id + "/CPU", label, "CPU", path, p.Threads));
                if (p.Gpu) targets.Add(new(id + "/Vulkan", label, "Vulkan", path, p.Threads));
            }
            if (p.CloudTurbo) targets.Add(new("groq/turbo", "whisper-large-v3-turbo", "Cloud", Threads: 0));
            if (p.CloudLarge) targets.Add(new("groq/large", "whisper-large-v3", "Cloud", Threads: 0));
            if (targets.Count == 0) throw new InvalidOperationException("請選擇至少一個測項。");
            if (targets.Any(t => t.Backend != "Cloud" && !WhisperModels.IsValid(t.ModelPath, t.Id.Split('/')[0]))) throw new InvalidOperationException("選定的本機模型尚未通過完整性與家族驗證，請先下載或匯入。");
            var endpoint = owner.Settings.ApiBaseUrl; var key = targets.Any(t => t.Backend == "Cloud") ? owner.Secrets.Load(endpoint) : "";
            if (targets.Any(t => t.Backend == "Cloud") && key.Length == 0) throw new InvalidOperationException("請先在『聽寫』儲存 API 金鑰，或關閉雲端測項。");
            Report("正在統一音訊格式（16 kHz／單聲道）…"); Partial.Clear(); Current = null;
            var audio = await BenchmarkAudioPreparation.PrepareAsync(AudioPath, Path.Combine(Root, "temp"), p.Language, token); prepared = audio.PreparedPath;
            var runner = new DesktopBenchmarkRunner(endpoint, key, p.GpuDevice, Report);
            Current = await new BenchmarkRunner(runner).RunAsync(audio, targets, p.Repeats, p.Scenario, BenchmarkHardware.Cpu, row => { Partial.Add(row); Changed?.Invoke(); }, token);
            History = await new BenchmarkHistoryStore(Root).SaveAsync(Current);
            Report(Current.Cancelled ? "Benchmark 已取消，已儲存完成的結果。" : "Benchmark 完成。數值只反映此音訊與當時負載，請同時檢查逐字稿品質。");
        }
        catch (OperationCanceledException) { Report("Benchmark 已取消。"); }
        finally { try { if (prepared != null && File.Exists(prepared)) File.Delete(prepared); } finally { End(); } }
    }
    private async Task AtomicWriteAsync<T>(string name, T value)
    {
        var path = Path.Combine(Root, name); var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(value, Json)); File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public void Dispose() { cancellation?.Cancel(); }
}
