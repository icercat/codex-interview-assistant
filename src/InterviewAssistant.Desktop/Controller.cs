using System.Diagnostics;
using System.Net.Http;
using System.Threading.Channels;
using InterviewAssistant.Desktop.Platform;
namespace InterviewAssistant.Desktop;
public sealed class Controller : IDisposable
{
    public AppSettings Settings { get; private set; } = new();
    public LocalStore Store { get; }
    public SecretStore Secrets { get; }
    public SessionRecord Session { get; private set; } = new();
    public List<SessionRecord> History { get; private set; } = [];
    public string Status { get; private set; } = "設定 Groq 並確認播放裝置後，即可開始面試。";
    public string CodexStatus { get; private set; } = "尚未檢查";
    public string ProtectionStatus { get; set; } = "正在初始化";
    public bool IsListening { get; private set; }
    public bool IsStopping { get; private set; }
    public bool IsAnswering { get; private set; }
    public double AudioLevel { get; private set; }
    public string CurrentQuestion { get; private set; } = "";
    public string Answer { get; private set; } = "開始面試，或輸入一個問題以取得 Codex 回答建議。";
    public event Action? Changed;
    public event Action? PreferencesChanged;
    private readonly AudioCapture capture = new();
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly CodexService codex = new();
    private CancellationTokenSource? listeningCts, answerCts;
    private Task? audioWorker;
    private Channel<float[]>? audioQueue;
    private AudioSegmenter? segmenter;
    private readonly object audioGate = new();
    private long generation;
    private string pendingQuestion = "";
    private readonly System.Windows.Threading.DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    public Controller(string root)
    {
        Store = new(root); Secrets = new(root);
        saveTimer.Tick += async (_, _) => { saveTimer.Stop(); try { await Store.SaveSettingsAsync(Settings); } catch (Exception e) { SetStatus("設定儲存失敗：" + e.Message); } };
    }
    public async Task InitializeAsync()
    {
        try { Settings = await Store.LoadSettingsAsync(); History = await Store.LoadSessionsAsync(); }
        catch (Exception e) { SetStatus("載入本機資料失敗：" + e.Message); }
        Session = new() { Company = Settings.Company, Position = Settings.Position };
    }
    public void Notify() => Changed?.Invoke();
    public void SetStatus(string text) { Status = text; Notify(); }
    public void PreferencesUpdated() { saveTimer.Stop(); saveTimer.Start(); PreferencesChanged?.Invoke(); }
    public async Task CheckCodexAsync()
    {
        CodexStatus = "正在檢查…"; Notify();
        try { CodexStatus = await codex.CheckLoginAsync(Settings.CodexPath, default); }
        catch (Exception e) { CodexStatus = e is OperationCanceledException ? "檢查逾時，請確認 Codex CLI" : e.Message; }
        Notify();
    }
    public async Task TestSpeechAsync()
    {
        SetStatus("正在測試 Groq 語音連線…");
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var text = await new GroqTranscriber(http).TranscribeAsync(WavEncoder.Encode(new float[16000]), Settings, Secrets.Load(Settings.ApiBaseUrl), default);
            SetStatus($"Groq 連線成功（{stopwatch.ElapsedMilliseconds} ms）；靜音樣本測試完成。{(text.Length > 0 ? "請再播放語音確認辨識。" : "")}");
        }
        catch (Exception e) { SetStatus(e is TaskCanceledException ? "語音測試逾時，請檢查網路後重試。" : e.Message); }
    }
    public Task StartListeningAsync(bool meterOnly = false)
    {
        if (IsListening || IsStopping) return Task.CompletedTask;
        try
        {
            var speechSettings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(Settings))!;
            var key = meterOnly ? "" : Secrets.Load(speechSettings.ApiBaseUrl);
            if (!meterOnly && string.IsNullOrEmpty(key)) { SetStatus("請先在『聽寫』儲存 Groq API 金鑰；可到『音訊』先測試音量。"); return Task.CompletedTask; }
            var localGeneration = ++generation;
            listeningCts = new(); var token = listeningCts.Token;
            segmenter = new(Math.Clamp(speechSettings.ChunkSeconds, 2, 20));
            audioQueue = Channel.CreateBounded<float[]>(new BoundedChannelOptions(3) { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait });
            var queue = audioQueue;
            var lastMeter = Stopwatch.StartNew();
            IsListening = true;
            if (!meterOnly) audioWorker = ConsumeAudioAsync(queue, speechSettings, key, token, localGeneration);
            capture.Start(speechSettings.UseMicrophone, speechSettings.AudioDeviceId, samples =>
            {
                if (token.IsCancellationRequested || generation != localGeneration) return;
                if (lastMeter.ElapsedMilliseconds >= 100)
                {
                    var peak = samples.Select(Math.Abs).DefaultIfEmpty(0).Max(); lastMeter.Restart();
                    _ = Application.Current.Dispatcher.InvokeAsync(() => { if (generation == localGeneration) { AudioLevel = Math.Clamp(peak * 100, 0, 100); if (!meterOnly) Session.AudioSeconds += 0.1; Notify(); } });
                }
                if (meterOnly) return;
                lock (audioGate)
                {
                    foreach (var chunk in segmenter!.Push(samples))
                        if (!queue.Writer.TryWrite(chunk))
                            _ = Application.Current.Dispatcher.InvokeAsync(() => { if (generation == localGeneration) { ClearPending(); SetStatus("轉錄佇列已滿，已暫停聆聽。請縮短面試背景、檢查網路後重啟。"); } });
                }
            }, error => _ = Application.Current.Dispatcher.InvokeAsync(() => { if (generation == localGeneration) { ClearPending(); SetStatus(error + "，請重新選擇音訊裝置。"); } }));
            SetStatus(meterOnly ? "音量測試中・播放 Meet／Teams 的聲音，確認音量條有反應。此模式不傳送音訊。" : "正在聆聽・音訊傳送至 Groq。請確認會議喇叭與擷取裝置相同。");
        }
        catch (Exception e) { ClearPending(); SetStatus("無法開始擷取：" + e.Message); }
        return Task.CompletedTask;
    }
    private async Task ConsumeAudioAsync(Channel<float[]> queue, AppSettings settings, string key, CancellationToken token, long localGeneration)
    {
        try
        {
            await foreach (var chunk in queue.Reader.ReadAllAsync(token))
            {
                var result = await new GroqTranscriber(http).TranscribeAsync(WavEncoder.Encode(chunk), settings, key, token);
                if (string.IsNullOrWhiteSpace(result)) continue;
                await Application.Current.Dispatcher.InvokeAsync(async () =>
                {
                    if (token.IsCancellationRequested || generation != localGeneration) return;
                    Session.Transcript = (Session.Transcript + (Session.Transcript.Length > 0 ? "\n" : "") + result);
                    if (Session.Transcript.Length > 200000) { Session.Transcript = Session.Transcript[^200000..]; SetStatus("逐字稿已達本機顯示上限，保留最近內容。"); }
                    Notify(); await SaveSessionAsync();
                    if (Settings.AutoAnswer)
                    {
                        if (IsAnswering) { pendingQuestion = (pendingQuestion + "\n" + result).Trim(); if (pendingQuestion.Length > 6000) { pendingQuestion = pendingQuestion[^6000..]; SetStatus("待回答問題過長，僅保留最近內容；完整文字可查看逐字稿。"); } }
                        else await AskAsync(result);
                    }
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { await Application.Current.Dispatcher.InvokeAsync(() => { if (generation == localGeneration) { ClearPending(); SetStatus(e is TaskCanceledException ? "Groq 回應逾時，已暫停。請檢查網路後重試。" : e.Message); } }); }
    }
    public async Task StopListeningAsync()
    {
        if (!IsListening || IsStopping) return;
        IsStopping = true; IsListening = false; capture.Stop(); AudioLevel = 0;
        lock (audioGate) { var tail = segmenter?.Flush(); if (tail != null && !(audioQueue?.Writer.TryWrite(tail) ?? false)) SetStatus("最後音訊片段未加入：待轉錄佇列已滿。"); audioQueue?.Writer.TryComplete(); }
        Notify();
        try { if (audioWorker != null) await audioWorker.WaitAsync(TimeSpan.FromSeconds(35)); }
        catch (TimeoutException) { listeningCts?.Cancel(); SetStatus("最後片段等待逾時，已取消待轉錄音訊。"); }
        finally { listeningCts?.Cancel(); listeningCts?.Dispose(); listeningCts = null; IsStopping = false; Notify(); }
        await SaveSessionAsync();
    }
    public void ClearPending()
    {
        generation++; capture.Stop(); listeningCts?.Cancel(); listeningCts?.Dispose(); listeningCts = null;
        audioQueue?.Writer.TryComplete(); IsListening = IsStopping = false; AudioLevel = 0; pendingQuestion = ""; Notify();
    }
    public async Task AskAsync(string question, string? imagePath = null)
    {
        question = question.Trim(); if (question.Length == 0 && imagePath == null) { SetStatus("請輸入或選取一個面試問題。"); return; }
        if (IsAnswering) { SetStatus("Codex 正在回答；請先停止，或等待完成後再送出。"); return; }
        if (question.Length == 0) question = "請分析這張面試題目截圖，提供解題思路與回答。";
        IsAnswering = true; CurrentQuestion = question; Answer = "Codex 正在整理回答…"; answerCts = new(); Notify();
        try
        {
            Answer = await codex.AnswerAsync(Settings, Session.Turns, question, imagePath, Path.Combine(Store.Root, "codex-workspace"), answerCts.Token);
            Session.Turns.Add(new() { Question = question, Answer = Answer });
            if (Session.Turns.Count > 300) Session.Turns.RemoveAt(0);
            await SaveSessionAsync(); SetStatus("回答完成。可追問、複製或查看歷史。");
        }
        catch (OperationCanceledException) { Answer = "已停止生成。"; SetStatus("Codex 回答已取消。"); }
        catch (Exception e) { Answer = "未取得回答。"; SetStatus(e.Message); }
        finally { IsAnswering = false; answerCts?.Dispose(); answerCts = null; Notify(); }
        if (pendingQuestion.Length > 0 && Settings.AutoAnswer && IsListening)
        { var next = pendingQuestion; pendingQuestion = ""; await AskAsync(next); }
    }
    public void StopAnswer() { pendingQuestion = ""; answerCts?.Cancel(); }
    public async Task SaveSessionAsync()
    {
        Session.Company = Settings.Company; Session.Position = Settings.Position;
        if (Session.Turns.Count > 0 || Session.Transcript.Length > 0) await Store.SaveSessionAsync(Session);
    }
    public async Task RefreshHistoryAsync() { History = await Store.LoadSessionsAsync(); Notify(); }
    public async Task NewSessionAsync()
    {
        if (IsAnswering) { SetStatus("請先停止目前回答，再建立新面試。"); return; }
        if (IsListening || IsStopping) { SetStatus("請先暫停聆聽並等待轉錄完成，再建立新面試。"); return; }
        await SaveSessionAsync(); Session = new() { Company = Settings.Company, Position = Settings.Position }; CurrentQuestion = ""; Answer = "新面試已就緒。"; Notify();
    }
    public void Dispose() { saveTimer.Stop(); ClearPending(); StopAnswer(); http.Dispose(); }
}
