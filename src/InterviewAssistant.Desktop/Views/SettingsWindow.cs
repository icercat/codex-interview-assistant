using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using InterviewAssistant.Desktop.Platform;
namespace InterviewAssistant.Desktop.Views;
public sealed class SettingsWindow : Window
{
    private readonly Controller c;
    private readonly StackPanel page = new() { Margin = new(24, 16, 24, 24) };
    private readonly TextBlock heading = UI.Text("首頁", 24), status = UI.Text("", 13, true);
    private readonly ListBox navigation = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private GlobalHotkeys? hotkeys;
    private ProcessCaptureGuard? captureGuard;
    private OverlayWindow? overlay;
    private ProgressBar? meter;
    private TextBlock? loginState, protectionState, modelMemory;
    private Button? unloadModel;
    private readonly (string Name, string Glyph, string Keywords)[] routes = [("首頁", "\uE80F", "home 開始 面試"), ("一般", "\uE713", "置頂 啟動"), ("外觀", "\uE790", "字體 透明度 主題"), ("聽寫", "\uE720", "groq api 金鑰 模型 語言 轉錄"), ("音訊", "\uE767", "meet teams 瀏覽器 麥克風 喇叭 耳機 裝置 音量"), ("Benchmark", "\uE9D9", "benchmark whisper CPU GPU Broadcast 效能 測試"), ("Codex", "\uE756", "登入 CLI 回答 長度"), ("面試背景", "\uE8A5", "履歷 公司 職位 職缺"), ("快捷鍵", "\uE765", "鍵盤 熱鍵"), ("歷史紀錄", "\uE81C", "匯出 刪除 問答"), ("隱私與資料", "\uE72E", "共享 隱藏 保護 儲存")];
    public SettingsWindow(Controller controller)
    {
        c = controller; Style = (Style)Application.Current.FindResource(typeof(Window)); Title = "設定 — Codex 面試助手"; Width = 1040; Height = 780; MinWidth = 920; MinHeight = 620; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new Grid { Background = UI.Brush("#1E1E1E") }; root.ColumnDefinitions.Add(new() { Width = new(215) }); root.ColumnDefinitions.Add(new());
        var sidebar = new DockPanel { Margin = new(10, 12, 10, 12) };
        var search = UI.Input("", _ => { }, "搜尋設定"); search.Tag = "搜尋設定…"; search.ToolTip = "搜尋分類、Groq、金鑰或 Meet／Teams"; search.Margin = new(0, 0, 0, 16);
        search.TextChanged += (_, _) => { foreach (ListBoxItem item in navigation.Items) { var route = routes[(int)item.Tag]; item.Visibility = (route.Name + " " + route.Keywords).Contains(search.Text, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed; } };
        DockPanel.SetDock(search, Dock.Top); sidebar.Children.Add(search);
        foreach (var route in routes)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal }; var icon = UI.Text(route.Glyph, 16); icon.FontFamily = new("Segoe MDL2 Assets"); icon.Foreground = UI.Brush("#21A0FF"); icon.Width = 30; row.Children.Add(icon); row.Children.Add(UI.Text(route.Name));
            navigation.Items.Add(new ListBoxItem { Content = row, Tag = navigation.Items.Count, ToolTip = route.Name });
        }
        navigation.SelectionChanged += (_, _) => { if (navigation.SelectedItem is ListBoxItem selected) BuildPage(routes[(int)selected.Tag].Name); };
        sidebar.Children.Add(navigation);
        root.Children.Add(new Border { Background = UI.Brush("#292929"), BorderBrush = UI.Brush("#3B3B3B"), BorderThickness = new(0, 0, 1, 0), Child = sidebar });
        var main = new DockPanel(); Grid.SetColumn(main, 1); root.Children.Add(main);
        var top = new Border { BorderBrush = UI.Brush("#3B3B3B"), BorderThickness = new(0, 0, 0, 1), Padding = new(24, 17, 24, 16), Child = heading }; DockPanel.SetDock(top, Dock.Top); main.Children.Add(top);
        var bottom = new Border { BorderBrush = UI.Brush("#3B3B3B"), BorderThickness = new(0, 1, 0, 0), Padding = new(24, 12, 24, 12), Child = status }; DockPanel.SetDock(bottom, Dock.Bottom); main.Children.Add(bottom);
        main.Children.Add(new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }); Content = root;
        c.Changed += Refresh; c.PreferencesChanged += ApplyPreferences;
        SourceInitialized += (_, _) => { captureGuard = new(() => c.Settings.ExcludeFromCapture, error => { c.ProtectionStatus = error; c.Notify(); }); ApplyPreferences(); hotkeys = new(this, Hotkey); c.SetStatus(hotkeys.Register(c.Settings.HotkeysEnabled)); };
        Loaded += async (_, _) => { await c.CheckCodexAsync(); };
        Closing += async (_, e) =>
        {
            if (c.Benchmarks.Busy) { e.Cancel = true; await c.Benchmarks.CancelAndWaitAsync(); Close(); return; }
            overlay?.Close(); hotkeys?.Dispose(); captureGuard?.Dispose(); timer.Stop(); c.Changed -= Refresh; c.PreferencesChanged -= ApplyPreferences;
        };
        timer.Tick += (_, _) => Refresh(); timer.Start(); navigation.SelectedIndex = 0;
    }
    public void ShowOverlay()
    {
        if (overlay == null || !overlay.IsLoaded) { overlay = new(c) { Owner = this }; overlay.Closed += (_, _) => overlay = null; }
        overlay.Show(); overlay.Activate();
    }
    private async void Hotkey(int id)
    {
        try
        {
            if (id == 1) { captureGuard?.ToggleVisibility(); }
            if (id == 2) { if (c.IsListening) await c.StopListeningAsync(); else await c.StartListeningAsync(); }
            if (id == 3) { ShowOverlay(); if (c.IsAnswering) c.StopAnswer(); else await c.AskAsync(overlay?.QuestionText ?? ""); }
        } catch (Exception e) { c.SetStatus(e.Message); }
    }
    private void ApplyPreferences()
    {
        FontSize = c.Settings.FontSize;
        _ = CaptureProtection.Apply(this, c.Settings.ExcludeFromCapture);
        overlay?.ApplyPreferences(); c.ProtectionStatus = captureGuard?.ApplyAll() ?? CaptureProtection.Apply(this, c.Settings.ExcludeFromCapture); hotkeys?.Register(c.Settings.HotkeysEnabled); Refresh();
    }
    private void Refresh()
    {
        status.Text = c.Status;
        if (meter != null) meter.Value = c.AudioLevel;
        if (loginState != null) loginState.Text = c.CodexStatus;
        if (protectionState != null) protectionState.Text = c.ProtectionStatus;
        if (modelMemory != null) modelMemory.Text = c.ModelMemoryStatus;
        if (unloadModel != null) unloadModel.IsEnabled = c.CanUnloadIdleModel;
    }
    private void Change(Action action) { action(); c.PreferencesUpdated(); }
    private void BuildPage(string name)
    {
        page.Children.Clear(); meter = null; loginState = protectionState = modelMemory = null; unloadModel = null; heading.Text = name;
        switch (name)
        {
            case "首頁": BuildHome(); break;
            case "一般":
                page.Children.Add(UI.Group("視窗與操作", UI.Row("面試視窗置頂", "開啟面試浮窗時保持在其他視窗上方。", UI.Toggle(c.Settings.AlwaysOnTop, v => Change(() => c.Settings.AlwaysOnTop = v), "面試視窗置頂")), UI.Row("開始面試", "設定面試背景後，開啟逐字稿與回答面板。", UI.Button("開啟面試助手", ShowOverlay, true))));
                page.Children.Add(UpdatePanel.Build(this, c));
                break;
            case "外觀": BuildAppearance(); break;
            case "聽寫": BuildSpeech(); break;
            case "音訊": BuildAudio(); break;
            case "Benchmark": page.Children.Add(new BenchmarkPage(c)); break;
            case "Codex": BuildCodex(); break;
            case "面試背景": BuildProfile(); break;
            case "快捷鍵": BuildHotkeys(); break;
            case "歷史紀錄": _ = BuildHistoryAsync(); break;
            case "隱私與資料": BuildPrivacy(); break;
        }
        Refresh();
    }
    private void BuildHome()
    {
        var metrics = new UniformGrid { Columns = 3, Margin = new(0, 8, 0, 8) };
        foreach (var (value, label) in new[] { (c.History.Count.ToString(), "已儲存面試"), (c.History.Sum(s => s.Turns.Count).ToString(), "回答建議"), (c.History.Sum(s => s.AudioSeconds / 60).ToString("0.0"), "聆聽分鐘") })
        {
            var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center }; var number = UI.Text(value, 28); number.FontWeight = FontWeights.SemiBold; number.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(number); var caption = UI.Text(label, 13, true); caption.Margin = new(0, 6, 0, 0); p.Children.Add(caption);
            metrics.Children.Add(new Border { Background = UI.Brush("#1E1E1E"), CornerRadius = new(10), BorderBrush = UI.Brush("#404040"), BorderThickness = new(1), Padding = new(16), Margin = new(0, 0, 10, 0), Child = p });
        }
        page.Children.Add(UI.Group("你的面試活動", metrics));
        loginState = UI.Text(c.CodexStatus, 14, true); protectionState = UI.Text(c.ProtectionStatus, 13, true);
        page.Children.Add(UI.Group("開始一場面試", UI.Row("Codex", "使用本機 Codex CLI 的登入帳號。", loginState), UI.Row("共享畫面隱藏", "啟用狀態不代表所有通話平台均已驗證。", protectionState), UI.Actions(UI.Button("開啟面試助手", ShowOverlay, true), UI.AsyncButton("新增面試", async () => { await c.NewSessionAsync(); ShowOverlay(); }, c))));
        page.Children.Add(UI.Group("最近面試", c.History.Count == 0 ? UI.Text("還沒有紀錄。開始面試後，問答與逐字稿會儲存在這台電腦。", 14, true) : UI.Text(string.Join("\n\n", c.History.Take(5)), 14)));
    }
    private void BuildAppearance()
    {
        page.Children.Add(UI.Group("閱讀與浮窗", UI.Row("介面風格", "依 TypeWhisper Windows 版設定介面呈現。", UI.Text("深色", 14, true)), UI.Row("文字大小", "面試視窗與設定介面使用相同字級。", UI.Choice(new[] { ("標準 14", 14d), ("較大 16", 16d), ("大字 18", 18d) }, c.Settings.FontSize, v => Change(() => c.Settings.FontSize = v), "文字大小")), UI.Row("浮窗透明度", "影響整個面試浮窗，文字也會一起變淡。", UI.Choice(new[] { ("100%", 1d), ("90%", .9), ("80%", .8) }, c.Settings.OverlayOpacity, v => Change(() => c.Settings.OverlayOpacity = v), "浮窗透明度"))));
    }
    private void BuildSpeech()
    {
        var settings = c.Settings;
        var providers = Enum.GetValues<SpeechProvider>();
        var fallbackOptions = new List<(string, SpeechProvider?)> { ("無後援", null) };
        fallbackOptions.AddRange(providers.Where(p => p != settings.SpeechProvider).Select(p => (p.Label(), (SpeechProvider?)p)));
        page.Children.Add(UI.Group("提供商",
            UI.Row("主要提供商", "CPU.Local 在本機使用 CPU；Vulkan.Local 使用 GPU。變更於下次聆聽生效。",
                UI.Choice(providers.Select(p => (p.Label(), p)), settings.SpeechProvider, p =>
                {
                    Change(() => { settings.SpeechProvider = p; if (settings.SpeechFallback == p) settings.SpeechFallback = null; });
                    BuildPage("聽寫");
                }, "主要提供商")),
            UI.Row("失敗後援", "主要提供商失敗時改用後援處理該段音訊。選擇 Groq 會將該段上傳至設定的 API。",
                UI.Choice(fallbackOptions, settings.SpeechFallback, v => { Change(() => settings.SpeechFallback = v); BuildPage("聽寫"); }, "失敗後援")),
            UI.Row("口語語言", "中英混用可選自動辨識。", UI.Choice(new[] { ("自動辨識", ""), ("中文", "zh"), ("英文", "en"), ("日文", "ja") }, settings.SpeechLanguage, v => Change(() => settings.SpeechLanguage = v), "口語語言")),
            UI.AsyncButton("測試聽寫（內建英文音訊）", c.TestSpeechAsync, c, true)));
        if (settings.SpeechProvider != SpeechProvider.Groq || settings.SpeechFallback is SpeechProvider.CpuLocal or SpeechProvider.VulkanLocal)
            BuildLocalSpeech();
        if (settings.SpeechProvider == SpeechProvider.Groq || settings.SpeechFallback == SpeechProvider.Groq)
            BuildCloudSpeech();
        page.Children.Add(UI.Group("分段與觸發", UI.Row("最長語音片段", "遇到停頓會提前轉錄；越短的片段會增加請求頻率。", UI.Choice(new[] { ("4 秒", 4), ("8 秒", 8), ("12 秒", 12), ("16 秒", 16) }, settings.ChunkSeconds, v => Change(() => settings.ChunkSeconds = v), "最長語音片段")), UI.Row("自動回答", "開啟後，每段轉錄會送往 Codex；可在逐字稿修正後手動提問。", UI.Toggle(settings.AutoAnswer, v => Change(() => settings.AutoAnswer = v), "自動回答"))));
    }

    private void BuildLocalSpeech()
    {
        var settings = c.Settings;
        var models = Benchmark.WhisperModels.All;
        var state = UI.Text("", 13, true);
        modelMemory = UI.Text(c.ModelMemoryStatus, 13, true);
        unloadModel = UI.Button("立即卸載", c.UnloadIdleModel);
        unloadModel.HorizontalAlignment = HorizontalAlignment.Left;
        unloadModel.Margin = new Thickness(0, 8, 0, 0);
        var memoryControls = new StackPanel();
        memoryControls.Children.Add(modelMemory);
        memoryControls.Children.Add(unloadModel);
        int refreshVersion = 0;
        async Task RefreshModelAsync()
        {
            var id = settings.LocalSpeechModel;
            var version = ++refreshVersion;
            state.Text = "正在檢查模型…";
            try
            {
                var description = await Task.Run(() => c.Benchmarks.ModelStatus(id));
                if (version == refreshVersion) state.Text = description;
            }
            catch (Exception e) { if (version == refreshVersion) state.Text = e.Message; }
        }
        async Task PrepareAsync(string? path)
        {
            try { await c.Benchmarks.PrepareModelAsync(settings.LocalSpeechModel, path); }
            finally { await RefreshModelAsync(); }
        }
        var threads = new[] { 1, 2, 4, 6, 8, 12, 16, 24, 32, 64, settings.LocalSpeechThreads }.Distinct().Order();
        page.Children.Add(UI.Group("本機 Whisper",
            UI.Row("本機模型", "CPU 與 Vulkan 共用權重，可使用在 Benchmark 準備好的模型。",
                UI.Choice(models.Select(m => ($"{m.Name}（約 {m.ApproximateBytes / 1e6:0} MB）", m.Id)), settings.LocalSpeechModel,
                    v => { Change(() => settings.LocalSpeechModel = v); _ = RefreshModelAsync(); }, "本機模型")),
            UI.Row("模型檔案", "", state),
            UI.Row("模型記憶體狀態", "閒置模式會顯示卸載倒數，也可以立即卸載。", memoryControls),
            UI.Actions(UI.AsyncButton("下載模型", () => PrepareAsync(null), c), UI.AsyncButton("匯入 GGML", async () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Whisper GGML 模型|*.bin" };
                if (dialog.ShowDialog(this) == true) await PrepareAsync(dialog.FileName);
            }, c), UI.Button("取消下載／匯入", () => { if (c.Benchmarks.Busy) c.Benchmarks.Cancel(); })),
            UI.Row("模型保留時間", "整場模式在暫停時保留模型，按浮窗的「結束會議」才釋放。本機聽寫設定於下場會議生效。",
                UI.Choice(new[] { ("閒置 1 分鐘", 1), ("閒置 5 分鐘", 5), ("閒置 15 分鐘", 15), ("閒置 30 分鐘", 30), ("持續整場會議", 0) },
                    settings.LocalModelIdleMinutes, v => Change(() => settings.LocalModelIdleMinutes = v), "模型保留時間")),
            UI.Row("推論執行緒", "CPU 推論及 Vulkan 的 CPU 工作所使用的執行緒數量。",
                UI.Choice(threads.Select(n => ($"{n} 個執行緒", n)), settings.LocalSpeechThreads,
                    v => Change(() => settings.LocalSpeechThreads = v), "推論執行緒"))));
        _ = RefreshModelAsync();
    }

    private void BuildCloudSpeech()
    {
        var endpoint = UI.Input(c.Settings.ApiBaseUrl, _ => { }, "API 基底網址");
        var key = new PasswordBox(); System.Windows.Automation.AutomationProperties.SetName(key, "Groq API 金鑰"); key.ToolTip = "輸入金鑰後按儲存；現有金鑰不顯示於畫面。";
        var keyState = UI.Text(c.Secrets.Load(c.Settings.ApiBaseUrl).Length > 0 ? "已儲存金鑰" : "尚未設定金鑰", 13, true);
        endpoint.LostKeyboardFocus += (_, _) => { try { var url = EndpointPolicy.Normalize(endpoint.Text); Change(() => c.Settings.ApiBaseUrl = url); keyState.Text = c.Secrets.Load(url).Length > 0 ? "此端點已儲存金鑰" : "此端點尚未設定金鑰"; key.Clear(); c.SetStatus("端點已更新，金鑰依網址分開儲存。"); } catch (Exception e) { c.SetStatus(e.Message); endpoint.Text = c.Settings.ApiBaseUrl; } };
        page.Children.Add(UI.Group("Groq 設定",
            UI.Row("Groq 模型", "", UI.Choice(new[] { ("Whisper Large V3 Turbo", "whisper-large-v3-turbo"), ("Whisper Large V3", "whisper-large-v3") }, c.Settings.SpeechModel, v => Change(() => c.Settings.SpeechModel = v), "Groq 模型")),
            UI.Row("API 基底網址", "預設連接 Groq；可指定相容的 HTTPS 轉錄端點。", endpoint), UI.Row("API 金鑰", "僅保存在這台電腦，使用 Windows 帳號加密。", key), keyState,
            UI.Actions(UI.Button("儲存金鑰", () => { try { var url = EndpointPolicy.Normalize(endpoint.Text); if (string.IsNullOrWhiteSpace(key.Password)) { c.SetStatus("請輸入要儲存的 Groq API 金鑰。"); return; } c.Settings.ApiBaseUrl = url; c.Secrets.Save(url, key.Password); key.Clear(); keyState.Text = "已儲存金鑰"; c.PreferencesUpdated(); c.SetStatus("Groq 金鑰已加密儲存。"); } catch (Exception e) { c.SetStatus(e.Message); } }, true), UI.Button("移除金鑰", () => { c.Secrets.Remove(c.Settings.ApiBaseUrl); keyState.Text = "尚未設定金鑰"; c.SetStatus("已移除此端點的金鑰。"); }))));
    }
    private void BuildAudio()
    {
        var help = UI.Text("Meet 網頁版、Teams 網頁版／桌面版：選擇與會議喇叭相同的播放裝置。Chrome／Edge 的聲音也從該裝置擷取，無須安裝擴充功能。", 14, true); help.Margin = new(0, 0, 0, 16); page.Children.Add(help);
        var source = UI.Choice(new[] { ("系統播放音訊（面試官）", false), ("麥克風（自己的聲音）", true) }, c.Settings.UseMicrophone, v => { if (c.IsListening || c.IsStopping) { c.SetStatus("請先暫停音訊，再切換來源。"); BuildPage("音訊"); return; } Change(() => { c.Settings.UseMicrophone = v; c.Settings.AudioDeviceId = ""; }); BuildPage("音訊"); }, "音訊來源");
        var list = new List<(string, string)> { ("Windows 預設播放／錄音裝置", "") };
        try { list.AddRange(AudioCapture.Devices(c.Settings.UseMicrophone).Select(d => (d.Name, d.Id))); } catch (Exception e) { c.SetStatus(e.Message); }
        var device = UI.Choice(list, c.Settings.AudioDeviceId, v => { if (c.IsListening || c.IsStopping) { c.SetStatus("裝置變更會在下次開始聆聽時生效。"); } Change(() => c.Settings.AudioDeviceId = v); }, "擷取裝置");
        meter = new ProgressBar { Minimum = 0, Maximum = 100, Height = 10, Foreground = UI.Brush("#1697FF"), Background = UI.Brush("#1E1E1E") };
        page.Children.Add(UI.Group("音訊裝置", UI.Row("擷取來源", "面試通常使用系統播放音訊。", source), UI.Row("擷取裝置", "Teams 若指定另一組耳機，請在這裡選同一組。", device), UI.Row("即時音量", "播放會議聲音後，音量條應出現變化。", meter), UI.Actions(UI.AsyncButton("只測試音量", () => c.StartListeningAsync(true), c, true), UI.AsyncButton("暫停／完成轉錄", c.StopListeningAsync, c), UI.Button("重新整理裝置", () => BuildPage("音訊")))));
        page.Children.Add(UI.Group("相容性檢查", UI.Text("Google Meet 網頁版：確認分頁未靜音，Meet 喇叭與本程式選定裝置一致。\n\nMicrosoft Teams 網頁版：確認瀏覽器的網站聲音已開啟，並檢查 Teams 裝置設定。\n\nMicrosoft Teams 桌面版：在 Teams 選定喇叭後，本程式選擇相同裝置。\n\n藍牙耳機在切換通話模式時可能產生新裝置；若音量停止，暫停後重新整理並選擇目前的播放端點。", 14, true)));
    }
    private void BuildCodex()
    {
        loginState = UI.Text(c.CodexStatus, 14, true);
        var resolved = UI.Input("", _ => { }, "實際 Codex 路徑");
        resolved.IsReadOnly = true;
        var modelOptions = new ContentControl();
        var modelStatus = UI.Text("", 13, true);
        IReadOnlyList<CodexModelChoice> catalog = [];
        void ShowChoices()
        {
            var selected = c.Settings.CodexModel ?? "";
            var options = new List<(string, string)> { ("CLI 預設", "") };
            options.AddRange(catalog.Select(m => (m.Name, m.Id)));
            if (selected.Length != 0 && !options.Any(m => m.Item2 == selected)) options.Add((selected, selected));
            modelOptions.Content = UI.Choice(options, selected, id => Change(() => c.Settings.CodexModel = id), "Codex 模型");
        }
        var loadVersion = 0;
        async Task LoadModelsAsync()
        {
            var version = ++loadVersion;
            catalog = [];
            ShowChoices();
            try
            {
                var exe = CodexService.FindExecutable(c.Settings.CodexPath);
                resolved.Text = exe;
                resolved.ToolTip = exe;
                modelStatus.Text = "正在讀取 CLI 模型清單…";
                var available = await c.ListCodexModelsAsync(exe, default);
                if (version != loadVersion) return;
                catalog = available;
                ShowChoices();
                modelStatus.Text = available.Count > 0 ? "模型依登入帳號的存取權限而定。" : "CLI 未提供可選的模型。";
            }
            catch (Exception e)
            {
                if (version != loadVersion) return;
                if (e is FileNotFoundException) resolved.Text = e.Message;
                modelStatus.Text = e is OperationCanceledException ? "讀取模型清單逾時。" : e.Message;
            }
        }
        var path = UI.Input(c.Settings.CodexPath, v =>
        {
            Change(() => c.Settings.CodexPath = v.Trim().Trim('"'));
            ++loadVersion;
            try { resolved.Text = CodexService.FindExecutable(c.Settings.CodexPath); }
            catch (Exception e) { resolved.Text = e.Message; }
            resolved.ToolTip = resolved.Text;
            catalog = [];
            ShowChoices();
            modelStatus.Text = "按「重新整理模型」讀取此 CLI 的模型清單。";
        }, "Codex CLI 路徑");
        page.Children.Add(UI.Group("Codex 後端",
            UI.Row("CLI 路徑", "留空會自動尋找本機 Codex。", path),
            UI.Row("實際執行位置", "可選取並複製完整路徑。", resolved),
            UI.Row("Codex 模型", "選定後會用於下一個問題。", modelOptions), modelStatus,
            UI.Row("使用 Codex 記憶", "開啟後，本機 Codex 已有的記憶摘要會隨提問送出，供回答參考。本次問答不會寫入 Codex 記憶。",
                UI.Toggle(c.Settings.UseCodexMemories, v => Change(() => c.Settings.UseCodexMemories = v), "使用 Codex 記憶")),
            UI.Row("登入狀態", "沿用本機 Codex 帳號。", loginState),
            UI.Actions(UI.Button("選擇 codex.exe", () =>
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Codex CLI|codex.exe|執行檔|*.exe" };
                if (dialog.ShowDialog(this) == true) { path.Text = dialog.FileName; _ = LoadModelsAsync(); }
            }), UI.AsyncButton("重新整理模型", LoadModelsAsync, c), UI.AsyncButton("檢查 Codex", c.CheckCodexAsync, c))));
        _ = LoadModelsAsync();
        page.Children.Add(UI.Group("回答偏好", UI.Row("回答語言", "與語音辨識語言分開設定。", UI.Choice(new[] { ("繁體中文", "繁體中文"), ("English", "English") }, c.Settings.AnswerLanguage, v => Change(() => c.Settings.AnswerLanguage = v), "回答語言")), UI.Row("精簡回答", "先給重點與可口述的回答；關閉後提供完整說明。", UI.Toggle(c.Settings.Concise, v => Change(() => c.Settings.Concise = v), "精簡回答"))));
    }
    private void BuildProfile()
    {
        page.Children.Add(UI.Group("面試設定", UI.Row("公司", "本場面試的公司或團隊。", UI.Input(c.Settings.Company, v => Change(() => c.Settings.Company = v), "公司")), UI.Row("職位", "應徵職位與資歷程度。", UI.Input(c.Settings.Position, v => Change(() => c.Settings.Position = v), "職位"))));
        var resume = UI.Input(c.Settings.Resume, v => Change(() => c.Settings.Resume = v), "履歷背景", true, 190);
        page.Children.Add(UI.Group("履歷背景", UI.Text("回答將參考這些真實經歷；未提供的成果或數字會標示待補充。", 13, true), resume, UI.AsyncButton("匯入履歷（TXT／PDF／DOCX）", async () => { var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "履歷檔案|*.txt;*.pdf;*.docx" }; if (dialog.ShowDialog(this) == true) resume.Text = await Task.Run(() => ResumeImporter.Read(dialog.FileName)); }, c)));
        page.Children.Add(UI.Group("職缺描述", UI.Input(c.Settings.JobDescription, v => Change(() => c.Settings.JobDescription = v), "職缺描述", true)));
        page.Children.Add(UI.Group("回答風格", UI.Input(c.Settings.Instructions, v => Change(() => c.Settings.Instructions = v), "回答風格", true, 90)));
    }
    private void BuildHotkeys()
    {
        page.Children.Add(UI.Group("全域快捷鍵", UI.Row("啟用快捷鍵", "發生衝突時仍可使用畫面按鈕。", UI.Toggle(c.Settings.HotkeysEnabled, v => Change(() => c.Settings.HotkeysEnabled = v), "啟用快捷鍵")), UI.Row("顯示／收起面試浮窗", "Ctrl + Alt + H", UI.Text("Ctrl + Alt + H")), UI.Row("開始／暫停聆聽", "Ctrl + Alt + L", UI.Text("Ctrl + Alt + L")), UI.Row("送出問題／停止生成", "使用浮窗目前輸入的問題。", UI.Text("Ctrl + Alt + A"))));
    }
    private async Task BuildHistoryAsync()
    {
        await c.RefreshHistoryAsync();
        if (heading.Text != "歷史紀錄") return;
        page.Children.Clear();
        if (c.History.Count == 0) { page.Children.Add(UI.Group("面試紀錄", UI.Text("尚無問答紀錄。開始面試後會自動儲存。", 14, true))); return; }
        foreach (var session in c.History.Take(100))
        {
            page.Children.Add(UI.Group(session.ToString(), UI.Text(session.Turns.LastOrDefault()?.Question ?? session.Transcript[..Math.Min(session.Transcript.Length, 160)], 14, true), UI.Actions(UI.Button("查看", () => ShowHistory(session)), UI.AsyncButton("匯出文字", () => ExportAsync(session), c), UI.Button("刪除此場", () => ConfirmDelete(session)))));
        }
    }
    private void ShowHistory(SessionRecord session)
    {
        var window = new Window { Title = "面試紀錄", Width = 760, Height = 650, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var text = UI.Input(LocalStore.Export(session), _ => { }, "歷史問答", true); text.IsReadOnly = true; text.Height = double.NaN; text.Margin = new(20); window.Content = text;
        window.SourceInitialized += (_, _) => CaptureProtection.Apply(window, c.Settings.ExcludeFromCapture); window.Show();
    }
    private async Task ExportAsync(SessionRecord session)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "文字檔案|*.txt", FileName = "面試紀錄-" + session.StartedAt.ToString("yyyyMMdd-HHmm") + ".txt" };
        if (dialog.ShowDialog(this) == true) { await File.WriteAllTextAsync(dialog.FileName, LocalStore.Export(session)); c.SetStatus("問答紀錄已匯出。"); }
    }
    private void ConfirmDelete(SessionRecord session)
    {
        var confirm = new Window { Title = "刪除面試紀錄", Width = 430, Height = 210, ResizeMode = ResizeMode.NoResize, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Margin = new(24) }; panel.Children.Add(UI.Text("刪除此場面試的逐字稿與問答？此操作無法復原。"));
        panel.Children.Add(UI.Actions(UI.AsyncButton("確定刪除", async () => { await c.DeleteSessionAsync(session); confirm.Close(); await BuildHistoryAsync(); }, c), UI.Button("取消", confirm.Close)));
        confirm.Content = panel; confirm.SourceInitialized += (_, _) => CaptureProtection.Apply(confirm, c.Settings.ExcludeFromCapture); confirm.ShowDialog();
    }
    private void BuildPrivacy()
    {
        protectionState = UI.Text(c.ProtectionStatus, 13, true);
        page.Children.Add(UI.Group("共享畫面隱藏", UI.Row("排除助手視窗", "使用 Windows 擷取排除；請在實際通話的另一端確認。", UI.Toggle(c.Settings.ExcludeFromCapture, v => Change(() => c.Settings.ExcludeFromCapture = v), "排除助手視窗")), protectionState, UI.Text("此機制需 Windows 10 2004 或更新版本。不同會議軟體、擷取方式或外部拍攝的結果可能不同。", 13, true)));
        page.Children.Add(UI.Group("資料與傳送", UI.Text($"音訊：CPU.Local／Vulkan.Local 在本機處理。使用 Groq 轉錄（包含後援）時，會將該段音訊傳至 {c.SpeechDestination}。\n\nCodex：收到履歷背景、目前問題、最近問答與手動選擇的截圖。\n\n本機：儲存設定、加密的語音金鑰及面試紀錄；預設不保留音檔。", 14, true), UI.Row("本機資料位置", "可在檔案總管管理備份；金鑰只能由目前 Windows 帳號解密。", UI.Button("開啟資料夾", () => Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { c.Store.Root }, UseShellExecute = false })))));
    }
}
