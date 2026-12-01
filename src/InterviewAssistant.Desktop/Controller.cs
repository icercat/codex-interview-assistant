using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using InterviewAssistant.Desktop.Platform;
using InterviewAssistant.Desktop.Dictation;
namespace InterviewAssistant.Desktop;
public sealed class Controller : IDisposable
{
    public AppSettings Settings { get; private set; } = new();
    public Benchmark.BenchmarkController Benchmarks { get; }
    public LocalStore Store { get; }
    public SecretStore Secrets { get; }
    public SessionRecord Session { get; private set; } = new();
    public List<SessionRecord> History { get; private set; } = [];
    public string Status { get; private set; } = "選好聽寫提供商並確認播放裝置後，即可開始面試。";
    public string CodexStatus { get; private set; } = "尚未檢查";
    public string ProtectionStatus { get; set; } = "正在初始化";
    public bool IsListening { get; private set; }
    public bool IsStopping { get; private set; }
    public bool IsMeetingActive { get; private set; }
    public bool IsEndingMeeting { get; private set; }
    public bool IsPreparingUpdate { get; private set; }
    public bool CanInstallUpdate => !IsMeetingActive && !IsListening && !IsStopping && !IsEndingMeeting &&
        !IsAnswering && !IsTestingSpeech && !Benchmarks.Busy;
    public bool IsAnswering { get; private set; }
    public double AudioLevel { get; private set; }
    public string CurrentQuestion { get; private set; } = "";
    public string Answer { get; private set; } = "開始面試，或輸入一個問題以取得 Codex 回答建議。";
    public string SpeechDestination => Uri.TryCreate(Settings.ApiBaseUrl, UriKind.Absolute, out var uri) ? uri.Host : "尚未設定";
    public SpeechResult? LastSpeechResult { get; private set; }
    public bool IsTestingSpeech { get; private set; }
    private readonly CancellationTokenSource shutdown = new();
    public event Action? Changed;
    public event Action? PreferencesChanged;
    private readonly IAudioCapture capture;
    private readonly Func<AppSettings, SpeechRoute>? speechFactory;
    private SpeechRoute? meetingSpeech;
    private SpeechRoute? activeSpeech;
    private SpeechRoute? testSpeech;
    private AppSettings? meetingSpeechSettings;
    private bool meetingEnded;
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
    private readonly CodexService codex = new();
    private readonly ListeningSessions runs = new();
    private CancellationTokenSource? answerCts;
    private string pendingQuestion = "";
    private bool disposed;
    private readonly System.Windows.Threading.DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private readonly System.Windows.Threading.DispatcherTimer modelTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    public string ModelMemoryStatus
    {
        get
        {
            var status = (activeSpeech ?? meetingSpeech ?? testSpeech)?.ModelMemoryStatus;
            if (!string.IsNullOrEmpty(status)) return status;
            var providers = new SpeechProvider?[] { Settings.SpeechProvider, Settings.SpeechFallback };
            return string.Join("  /  ", providers.Distinct().Where(p => p is SpeechProvider.CpuLocal or SpeechProvider.VulkanLocal)
                .Select(p => $"{p!.Value.Label()} · 未載入"));
        }
    }
    public bool CanUnloadIdleModel => (activeSpeech ?? meetingSpeech)?.CanUnloadIdleModel == true;
    public void UnloadIdleModel()
    {
        if ((activeSpeech ?? meetingSpeech)?.UnloadIdleModel() == true)
            SetStatus("已卸載閒置模型。下次轉錄會重新載入。");
    }
    public Controller(string root) : this(root, new AudioCapture()) { }
    internal Controller(string root, IAudioCapture capture, Func<AppSettings, SpeechRoute>? speechFactory = null)
    {
        this.capture = capture;
        this.speechFactory = speechFactory;
        Store = new(root); Secrets = new(root); Benchmarks = new(this);
        string lastStatus = "";
        modelTimer.Tick += (_, _) =>
        {
            var current = ModelMemoryStatus;
            if (lastStatus == current) return;
            lastStatus = current;
            Notify();
        };
        modelTimer.Start();
        saveTimer.Tick += async (_, _) => { saveTimer.Stop(); try { await Store.SaveSettingsAsync(Settings); } catch (Exception e) { SetStatus("設定儲存失敗：" + e.Message); } };
    }
    public async Task InitializeAsync()
    {
        try { Settings = await Store.LoadSettingsAsync(); History = await Store.LoadSessionsAsync(); }
        catch (Exception e) { SetStatus("載入本機資料失敗：" + e.Message); }
        Session = new() { Company = Settings.Company, Position = Settings.Position };
        await Benchmarks.InitializeAsync();
    }
    public void Notify() { if (!disposed) Changed?.Invoke(); }
    public void SetStatus(string text) { Status = text; Notify(); }
    public void PreferencesUpdated() { saveTimer.Stop(); saveTimer.Start(); PreferencesChanged?.Invoke(); }
    internal bool TryBeginUpdate()
    {
        if (IsPreparingUpdate || !CanInstallUpdate) return false;
        IsPreparingUpdate = true;
        return true;
    }

    internal async Task SaveBeforeUpdateAsync()
    {
        if (!CanInstallUpdate) throw new InvalidOperationException("請先結束目前的會議或工作，再安裝更新。");
        saveTimer.Stop();
        await Store.SaveSettingsAsync(Settings);
        await SaveSessionAsync();
        if (!CanInstallUpdate) throw new InvalidOperationException("請先結束目前的會議或工作，再安裝更新。");
    }

    internal void FinishUpdatePreparation() => IsPreparingUpdate = false;
    public Task<IReadOnlyList<CodexModelChoice>> ListCodexModelsAsync(string path, CancellationToken token) =>
        codex.ListModelsAsync(path, token);
    public async Task CheckCodexAsync()
    {
        CodexStatus = "正在檢查…"; Notify();
        try { CodexStatus = await codex.CheckLoginAsync(Settings.CodexPath, default); }
        catch (Exception e) { CodexStatus = e is OperationCanceledException ? "檢查逾時，請確認 Codex CLI" : e.Message; }
        Notify();
    }
    public static byte[] ConnectionSample()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ConnectionTest.wav") ?? throw new InvalidOperationException("找不到語音測試樣本。");
        using var buffer = new MemoryStream(); stream.CopyTo(buffer); return buffer.ToArray();
    }
    public async Task TestSpeechAsync()
    {
        if (Benchmarks.Busy) { SetStatus("請先取消或完成 Benchmark，再測試語音連線。"); return; }
        if (IsTestingSpeech || IsListening || IsStopping || disposed) return;
        var settings = Snapshot();
        IsTestingSpeech = true;
        SetStatus($"正在測試 {settings.SpeechProvider.Label()}…");
        try
        {
            var watch = Stopwatch.StartNew();
            settings.SpeechLanguage = "en";
            using var speech = CreateSpeech(settings);
            testSpeech = speech;
            var result = await speech.TranscribeAsync(ConnectionSample(), shutdown.Token);
            SetStatus($"{DescribeResult(result)}・{watch.ElapsedMilliseconds} ms・{(string.IsNullOrWhiteSpace(result.Text) ? "未辨識到測試語音" : result.Text)}");
        } catch (Exception e) { SetStatus(e.Message); }
        finally { testSpeech = null; IsTestingSpeech = false; Notify(); }
    }
    private AppSettings Snapshot() => System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(Settings))!;
    private SpeechRoute CreateSpeech(AppSettings settings)
    {
        if (speechFactory != null) return speechFactory(settings);
        var key = settings.SpeechProvider == SpeechProvider.Groq || settings.SpeechFallback == SpeechProvider.Groq
            ? Secrets.Load(settings.ApiBaseUrl) : "";
        return SpeechFactory.Create(settings, Benchmarks.ModelRoot, http, key);
    }

    private static string DescribeResult(SpeechResult result) => result.PrimaryError is { } error
        ? $"已使用後援 {result.Provider.Label()}（{error}）" : $"轉錄提供商：{result.Provider.Label()}";
    public Task StartListeningAsync(bool meterOnly = false)
    {
        if (Benchmarks.Busy) { SetStatus("請先取消或完成 Benchmark，再開始聆聽。"); return Task.CompletedTask; }
        if (IsListening || IsStopping || IsEndingMeeting || IsTestingSpeech || disposed) return Task.CompletedTask;
        ListeningSession? run = null;
        try
        {
            var settings = Snapshot();
            var speechSettings = meetingSpeechSettings ?? settings;
            var speech = meterOnly ? null : meetingSpeech ?? CreateSpeech(speechSettings);
            var retain = speech != null &&
                (speechSettings.SpeechProvider != SpeechProvider.Groq ||
                    speechSettings.SpeechFallback is SpeechProvider.CpuLocal or SpeechProvider.VulkanLocal);
            if (speech != null && meetingEnded) ResetSession();
            run = runs.Start(settings.ChunkSeconds); var localRun = run;
            var session = Session; var baselineSeconds = session.AudioSeconds; var lastMeter = Stopwatch.StartNew();
            IsListening = true;
            LastSpeechResult = null;
            if (speech != null)
            {
                activeSpeech = speech;
                if (retain) { meetingSpeech = speech; meetingSpeechSettings = speechSettings; }
                run.Worker = ConsumeAudioAsync(run, speech, retain);
            }
            capture.Start(settings.UseMicrophone, settings.AudioDeviceId, samples =>
            {
                if (!runs.IsCurrent(localRun)) return;
                if (lastMeter.ElapsedMilliseconds >= 100)
                {
                    var peak = samples.Select(Math.Abs).DefaultIfEmpty(0).Max(); var elapsed = localRun.Clock.Elapsed.TotalSeconds; lastMeter.Restart();
                    _ = Application.Current.Dispatcher.InvokeAsync(() => { if (runs.IsCurrent(localRun)) { AudioLevel = Math.Clamp(peak * 100, 0, 100); if (!meterOnly) session.AudioSeconds = baselineSeconds + elapsed; Notify(); } });
                }
                if (meterOnly) return;
                lock (localRun.Gate)
                    foreach (var chunk in localRun.Segmenter.Push(samples))
                        if (!localRun.Queue.Writer.TryWrite(chunk))
                            _ = Application.Current.Dispatcher.InvokeAsync(() => { if (runs.IsCurrent(localRun)) { ClearPending(); SetStatus("轉錄佇列已滿，已暫停聆聽。請檢查網路或改用更快的模型。"); } });
            }, error => _ = Application.Current.Dispatcher.InvokeAsync(() => { if (runs.IsCurrent(localRun)) { ClearPending(); SetStatus(error + "，請重新選擇音訊裝置。"); } }));
            if (!meterOnly) IsMeetingActive = true;
            SetStatus(meterOnly ? "音量測試中・播放 Meet／Teams 的聲音，確認音量條有反應。此模式不傳送音訊。" : $"正在聆聽・{speechSettings.SpeechProvider.Label()}{(speechSettings.SpeechProvider == SpeechProvider.Groq ? $"（{new Uri(speechSettings.ApiBaseUrl).Host}）" : "")}。會議喇叭須與擷取裝置相同。");
        } catch (Exception e) { if (run == null || runs.IsCurrent(run)) ClearPending(); if (!IsMeetingActive) ReleaseMeetingSpeech(); SetStatus("無法開始擷取：" + e.Message); }
        return Task.CompletedTask;
    }
    private async Task ConsumeAudioAsync(ListeningSession run, SpeechRoute speech, bool retainedByMeeting)
    {
        using var ownedSpeech = retainedByMeeting ? null : speech;
        using var cancel = retainedByMeeting ? default : run.Token.Register(speech.Dispose);
        try
        {
            await foreach (var chunk in run.Queue.Reader.ReadAllAsync(run.Token))
            {
                var result = await speech.TranscribeAsync(WavEncoder.Encode(chunk), run.Token);
                if (!runs.IsCurrent(run)) return;
                if (LastSpeechResult?.Provider != result.Provider || result.PrimaryError != null)
                    SetStatus(DescribeResult(result));
                LastSpeechResult = result;
                if (!string.IsNullOrWhiteSpace(result.Text)) await ApplyTranscriptAsync(result.Text, run);
            }
        }
        catch (OperationCanceledException) when (run.Token.IsCancellationRequested) { }
        catch (Exception e)
        { if (!disposed) await Application.Current.Dispatcher.InvokeAsync(() => { if (runs.IsCurrent(run)) { ClearPending(); SetStatus(e.Message); } }); }
        finally { if (ReferenceEquals(activeSpeech, speech) && runs.IsCurrent(run)) activeSpeech = null; }
    }
    private async Task ApplyTranscriptAsync(string result, ListeningSession run)
    {
        if (!runs.IsCurrent(run)) return;
        Session.Transcript = (Session.Transcript + (Session.Transcript.Length > 0 ? "\n" : "") + result);
        if (Session.Transcript.Length > 200000) { Session.Transcript = Session.Transcript[^200000..]; SetStatus("逐字稿已達顯示上限，保留最近內容。"); }
        Notify(); await SaveSessionAsync();
        if (!runs.IsCurrent(run) || !Settings.AutoAnswer || IsEndingMeeting) return;
        if (IsAnswering)
        {
            pendingQuestion = (pendingQuestion + "\n" + result).Trim();
            if (pendingQuestion.Length > 6000) { pendingQuestion = pendingQuestion[^6000..]; SetStatus("待回答問題過長，僅保留最近內容；可從逐字稿手動選題。"); }
        }
        else _ = AskAsync(result);
    }
    public async Task StopListeningAsync()
    {
        var run = runs.Current; if (run == null || IsStopping) return;
        IsStopping = true; IsListening = false; capture.Stop(); run.Clock.Stop(); AudioLevel = 0;
        lock (run.Gate)
        { var tail = run.Segmenter.Flush(); if (tail != null && run.Worker != null && !run.Queue.Writer.TryWrite(tail)) SetStatus("最後片段未加入：待轉錄佇列已滿。"); run.Queue.Writer.TryComplete(); }
        Notify();
        try { if (run.Worker != null) await run.Worker.WaitAsync(TimeSpan.FromSeconds(35)); }
        catch (TimeoutException) { if (runs.IsCurrent(run)) SetStatus("最後片段等待逾時，已取消待轉錄音訊。"); }
        finally { if (runs.Finish(run)) { IsStopping = false; AudioLevel = 0; Notify(); } }
        await SaveSessionAsync();
    }
    public async Task EndMeetingAsync()
    {
        if (!IsMeetingActive || IsEndingMeeting || IsStopping || disposed) return;
        IsEndingMeeting = true;
        Notify();
        try
        {
            await StopListeningAsync();
            await SaveSessionAsync();
        }
        finally
        {
            ReleaseMeetingSpeech();
            StopAnswer();
            IsMeetingActive = false;
            IsEndingMeeting = false;
            meetingEnded = true;
            SetStatus("會議已結束。逐字稿仍可查看，已釋放本機模型。");
        }
    }

    private void ReleaseMeetingSpeech()
    {
        meetingSpeech?.Dispose();
        meetingSpeech = null;
        meetingSpeechSettings = null;
    }

    private void ResetSession()
    {
        meetingEnded = false;
        Session = new() { Company = Settings.Company, Position = Settings.Position };
        CurrentQuestion = "";
        Answer = "新面試已就緒。";
    }

    public void ClearPending() { runs.Clear(); activeSpeech = null; capture.Stop(); IsListening = IsStopping = false; AudioLevel = 0; pendingQuestion = ""; Notify(); }
    public async Task AskAsync(string question, string? imagePath = null)
    {
        if (Benchmarks.Busy) { SetStatus("請先取消或完成 Benchmark，再產生回答。"); return; }
        question = question.Trim(); if (question.Length == 0 && imagePath == null) { SetStatus("請輸入或選取一個面試問題。"); return; }
        if (IsEndingMeeting) return;
        if (IsAnswering || disposed) { SetStatus("Codex 正在回答；請先停止，或等待完成後再送出。"); return; }
        if (question.Length == 0) question = "請分析這張面試題目截圖，提供解題思路與回答。";
        var sourceSession = Session;
        IsAnswering = true; CurrentQuestion = question; Answer = "Codex 正在整理回答…"; answerCts = new(); Notify();
        try
        {
            var response = await codex.AnswerAsync(Settings, sourceSession.Turns, question, imagePath, Path.Combine(Store.Root, "codex-workspace"), answerCts.Token);
            if (!ReferenceEquals(sourceSession, Session) || disposed) return;
            Answer = response; sourceSession.Turns.Add(new() { Question = question, Answer = response });
            if (sourceSession.Turns.Count > 300) sourceSession.Turns.RemoveAt(0);
            await SaveSessionAsync(); SetStatus("回答完成。可追問、複製或查看歷史。");
        }
        catch (OperationCanceledException) { if (ReferenceEquals(sourceSession, Session)) { Answer = "已停止生成。"; SetStatus("Codex 回答已取消。"); } }
        catch (Exception e) { if (ReferenceEquals(sourceSession, Session)) { Answer = "未取得回答。"; SetStatus(e.Message); } }
        finally { IsAnswering = false; answerCts?.Dispose(); answerCts = null; Notify(); }
        if (pendingQuestion.Length > 0 && Settings.AutoAnswer && IsListening) { var next = pendingQuestion; pendingQuestion = ""; await AskAsync(next); }
    }
    public void StopAnswer() { pendingQuestion = ""; answerCts?.Cancel(); }
    public async Task SaveSessionAsync()
    {
        var session = Session; session.Company = Settings.Company; session.Position = Settings.Position;
        if (session.Turns.Count > 0 || session.Transcript.Length > 0) await Store.SaveSessionAsync(session);
    }
    public async Task DeleteSessionAsync(SessionRecord session)
    {
        if (ReferenceEquals(session, Session))
        {
            if (IsEndingMeeting) return;
            ClearPending();
            ReleaseMeetingSpeech();
            StopAnswer();
            IsMeetingActive = false;
            ResetSession();
            Answer = "面試紀錄已刪除。";
        }
        await Store.DeleteSessionAsync(session.Id); await RefreshHistoryAsync();
    }
    public async Task RefreshHistoryAsync() { History = await Store.LoadSessionsAsync(); Notify(); }
    public async Task NewSessionAsync()
    {
        if (IsAnswering || IsListening || IsStopping || IsEndingMeeting) { SetStatus("請先停止回答與聆聽，再建立新面試。"); return; }
        if (IsMeetingActive) await EndMeetingAsync();
        else await SaveSessionAsync();
        ResetSession(); Notify();
    }
    public void Dispose() { disposed = true; shutdown.Cancel(); Benchmarks.Dispose(); modelTimer.Stop(); saveTimer.Stop(); ClearPending(); ReleaseMeetingSpeech(); StopAnswer(); http.Dispose(); shutdown.Dispose(); }
}
