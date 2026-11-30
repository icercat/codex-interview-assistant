using System.Text;
using System.Text.Json;
using InterviewAssistant.Core.Benchmark;
using InterviewAssistant.Desktop.Benchmark;
namespace InterviewAssistant.Desktop.Views;

public sealed class BenchmarkPage : StackPanel
{
    private readonly Controller c;
    private readonly BenchmarkController b;
    private readonly StackPanel options = new(), results = new();
    private readonly TextBlock progress = UI.Text("", 13, true), audioName = UI.Text(""), winner = UI.Text("", 14);
    private readonly Dictionary<string, TextBlock> modelLabels = [];
    private readonly ComboBox history = new();
    private readonly TextBox details = UI.Input("點選測試結果查看逐字稿、每次計時與實際執行後端。", _ => { }, "Benchmark 結果詳情", true, 230);
    private readonly Button start, cancel;
    private BenchmarkSuite? selected;
    private BenchmarkSuite? lastCurrent;
    private bool rebuilding;
    private string modelId = "base";
    public BenchmarkPage(Controller controller)
    {
        c = controller; b = c.Benchmarks; var p = b.Preferences; selected = b.Current;
        Children.Add(UI.Text("在同一段音訊上比較本機與雲端 Whisper。CPU 與 Groq 預設開啟；Vulkan GPU 可選，避免預設占用 Broadcast 資源。", 14, true));
        options.Children.Add(UI.Group("音訊與測試情境",
            UI.Row("測試音訊", "內建約 3.5 秒英文語音。建議再用實際中英混合的面試片段測試；最長五分鐘。", audioName),
            UI.Actions(UI.Button("選擇音檔", SelectAudio), UI.Button("使用內建語音", () => { b.AudioPath = null; RefreshAudio(); })),
            UI.Row("語言", "所有測項使用同一語言提示。", UI.Choice(new[] { ("自動辨識", ""), ("中文", "zh"), ("英文", "en"), ("日文", "ja") }, p.Language, v => p.Language = v, "Benchmark 語言")),
            UI.Row("負載情境", "選擇 Broadcast 時，請自行開啟 Broadcast 與會議；本程式只記錄標籤及前後 GPU 快照，不模擬負載。", UI.Choice(new[] { ("一般", "一般"), ("Broadcast／會議負載（自行開啟）", "Broadcast／會議負載（自行開啟）") }, p.Scenario, v => p.Scenario = v, "負載情境")),
            UI.Row("重複次數", "本機先暖機一次，再計時；雲端每次為單一請求，失敗不重試。", UI.Choice(new[] { ("1 次", 1), ("3 次", 3), ("5 次", 5) }, p.Repeats, v => { p.Repeats = v; RefreshCost(); }, "重複次數"))));
        options.Children.Add(UI.Group("執行後端",
            UI.Row("本機 CPU", BenchmarkHardware.Cpu + "；預設使用約四分之一邏輯執行緒。", UI.Toggle(p.Cpu, v => p.Cpu = v, "Benchmark CPU")),
            UI.Row("CPU 執行緒", "也用於 GPU 後端的 CPU 工作。正式使用建議與 Broadcast 同時測量。", UI.Choice(new[] { 1, 2, 4, 6, 8, 12, 16, 24, 32, 48, 64 }.Append(p.Threads).Distinct().Order().Select(n => ($"{n} 執行緒", n)), p.Threads, v => p.Threads = v, "CPU 執行緒")),
            UI.Row("本機 Vulkan GPU", "選用；不會自動改用 CPU。實際裝置與後端會列在結果詳情。", UI.Toggle(p.Gpu, v => p.Gpu = v, "Benchmark Vulkan GPU")),
            UI.Row("Vulkan 裝置編號", "預設 0；請依結果詳情中的 ggml_vulkan 裝置清單核對顯示卡，切換電腦後可能不同。", UI.Choice(new[] { ("0（預設）", 0), ("1", 1), ("2", 2), ("3", 3) }, p.GpuDevice, v => p.GpuDevice = v, "Vulkan 裝置編號")),
            UI.Row("Groq Large V3 Turbo", "使用『聽寫』目前儲存的端點與金鑰。", UI.Toggle(p.CloudTurbo, v => { p.CloudTurbo = v; RefreshCost(); }, "Benchmark Groq Turbo")),
            UI.Row("Groq Large V3", "包含音訊上傳、服務處理與下載時間。", UI.Toggle(p.CloudLarge, v => { p.CloudLarge = v; RefreshCost(); }, "Benchmark Groq Large V3"))));
        var models = new StackPanel();
        foreach (var m in WhisperModels.All)
        {
            var label = UI.Text("", 12, true); modelLabels[m.Id] = label;
            models.Children.Add(UI.Row(m.Name + $"（約 {m.ApproximateBytes / 1e6:0} MB）", "勾選後會測試所選本機後端；模型需先下載或匯入。", UI.Toggle(p.Models.Contains(m.Id), v => { if (v) { if (!p.Models.Contains(m.Id)) p.Models.Add(m.Id); } else p.Models.Remove(m.Id); }, "測試 " + m.Name)));
            models.Children.Add(label);
        }
        models.Children.Add(UI.Row("準備模型", "從 whisper.cpp 官方 Hugging Face 來源下載 GGML，或匯入既有 .bin；權重不包含在安裝包。", UI.Choice(WhisperModels.All.Select(m => (m.Name, m.Id)), modelId, v => modelId = v, "準備的模型")));
        models.Children.Add(UI.Actions(UI.AsyncButton("下載模型", () => b.PrepareModelAsync(modelId, null), c), UI.AsyncButton("匯入 GGML", ImportModelAsync, c)));
        options.Children.Add(UI.Group("本機模型", models)); Children.Add(options);
        start = UI.AsyncButton("開始 Benchmark", b.RunAsync, c, true); cancel = UI.Button("取消測試／下載", b.Cancel);
        Children.Add(UI.Group("執行", cost, UI.Actions(start, cancel), progress));
        history.SelectionChanged += (_, _) => { if (!rebuilding && history.SelectedItem is ComboBoxItem item && item.Tag is BenchmarkSuite suite) { selected = suite; RenderResults(); } };
        Children.Add(UI.Group("測試結果", UI.Text("中位耗時越低越快；RTF < 1 表示快於即時。速度比較不代表辨識準確度。點選一列查看詳情。", 12, true), history, winner, results, details,
            UI.Actions(UI.AsyncButton("匯出 CSV", () => ExportAsync(false), c), UI.AsyncButton("匯出 JSON", () => ExportAsync(true), c))));
        details.IsReadOnly = true;
        Loaded += (_, _) => { b.Changed += Refresh; Refresh(); }; Unloaded += (_, _) => b.Changed -= Refresh;
        RefreshAudio(); RefreshCost(); Refresh();
    }
    private readonly TextBlock cost = UI.Text("", 13, true);
    private void RefreshCost() { var p = b.Preferences; cost.Text = $"目的地：{c.SpeechDestination} · 雲端共 {(Convert.ToInt32(p.CloudTurbo) + Convert.ToInt32(p.CloudLarge)) * p.Repeats} 次請求，可能產生費用。按開始後才會傳送選定音訊。"; }
    private void RefreshAudio() => audioName.Text = b.AudioPath == null ? "內建英文測試語音" : Path.GetFileName(b.AudioPath);
    private void SelectAudio()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "語音音檔|*.wav;*.mp3;*.m4a;*.flac;*.aiff|所有檔案|*.*" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) { b.AudioPath = dialog.FileName; RefreshAudio(); }
    }
    private async Task ImportModelAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Whisper GGML 模型|*.bin" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await b.PrepareModelAsync(modelId, dialog.FileName);
    }
    private void Refresh()
    {
        options.IsEnabled = start.IsEnabled = !b.Busy; cancel.IsEnabled = b.Busy; progress.Text = b.Status;
        foreach (var (id, label) in modelLabels) label.Text = b.ModelStatus(id);
        rebuilding = true; history.Items.Clear();
        foreach (var suite in b.History) history.Items.Add(new ComboBoxItem { Content = suite.ToString(), Tag = suite });
        if (!b.Busy && b.Current != null && !ReferenceEquals(lastCurrent, b.Current)) { selected = b.Current; lastCurrent = b.Current; }
        foreach (ComboBoxItem item in history.Items) if (ReferenceEquals(item.Tag, selected)) history.SelectedItem = item;
        rebuilding = false; RenderResults();
    }
    private void RenderResults()
    {
        results.Children.Clear(); var active = b.Busy && b.Current == null; var suite = active ? null : selected;
        var rows = active ? b.Partial : suite?.Results ?? [];
        winner.Text = suite == null ? "執行中的測項完成後會出現在下方。" : $"{suite.AudioSeconds:0.00} 秒音訊 · {suite.Scenario} · " + (suite.Fastest() is { } fastest ? $"最快：{fastest.Model}／{fastest.Backend}" : "尚無有效的成功測項。") + (suite.Cancelled ? " · 已取消" : "");
        results.Children.Add(UI.Text("模型／後端                    狀態        中位耗時        RTF        首次耗時", 12, true));
        foreach (var row in rows)
        {
            var stats = !row.MedianMs.HasValue || suite == null ? null : BenchmarkStatistics.From(row.Milliseconds, suite.AudioSeconds);
            var text = $"{row.Model}／{row.Backend}\n{row.Status}    {(stats == null ? "—" : $"{stats.MedianMs:0.0} ms    RTF {stats.RealTimeFactor:0.000}    {stats.RealtimeSpeed:0.0}×")}    首次 {row.FirstMs:0.0} ms";
            var button = UI.Button("", () => ShowDetail(row, suite)); button.Content = UI.Text(text, 13); button.HorizontalContentAlignment = HorizontalAlignment.Left; button.Margin = new(0, 5, 0, 0); results.Children.Add(button);
        }
    }
    private void ShowDetail(BenchmarkResult row, BenchmarkSuite? suite)
    {
        details.Text = $"{row.Model} · {row.Backend} · {row.Threads} 執行緒 · {row.Status}\n{suite?.Hardware}\n情境：{suite?.Scenario}\nSHA256：{suite?.AudioSha256}\n準備／載入：{row.SetupMs:0.0} ms\n首次：{row.FirstMs:0.0} ms（本機含程序啟動、載入及首次推論；雲端為第一個請求）\n重複計時 ms：{string.Join(", ", row.Milliseconds.Select(v => v.ToString("0.0")))}\n\n逐字稿：{row.Transcript}\n{row.Error}\n\nGPU 前：{row.EnvironmentBefore}\nGPU 後：{row.EnvironmentAfter}\n\n{row.RuntimeInfo}";
    }
    private async Task ExportAsync(bool json)
    {
        if (selected == null) throw new InvalidOperationException("請先選擇一筆已完成或已取消的測試。");
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "whisper-benchmark-" + selected.CreatedAt.ToString("yyyyMMdd-HHmm") + (json ? ".json" : ".csv"), Filter = json ? "JSON|*.json" : "CSV|*.csv" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) await File.WriteAllTextAsync(dialog.FileName, json ? JsonSerializer.Serialize(selected, new JsonSerializerOptions { WriteIndented = true }) : BenchmarkExport.Csv(selected), new UTF8Encoding(true));
    }
}
