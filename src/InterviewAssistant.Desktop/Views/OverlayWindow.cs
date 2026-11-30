using System.Drawing.Imaging;
using System.Windows.Interop;
namespace InterviewAssistant.Desktop.Views;
public sealed class OverlayWindow : Window
{
    private readonly Controller c;
    private readonly TextBox transcript = UI.Input("", _ => { }, "即時逐字稿", true);
    private readonly TextBox answer = UI.Input("", _ => { }, "Codex 回答建議", true);
    private readonly TextBox question = UI.Input("", _ => { }, "問題與追問", true, 66);
    private readonly TextBlock status = UI.Text("", 13, true), title = UI.Text("面試助手", 16);
    private readonly TextBlock modelMemory = UI.Text("", 13, true);
    private readonly ProgressBar meter = new() { Maximum = 100, Height = 6, Foreground = UI.Brush("#1697FF"), Background = UI.Brush("#383838"), Width = 110 };
    private readonly Button listen, endMeeting, send, stop;
    private readonly Grid columns = new();
    private bool compact;
    private string lastTranscript = "", lastAnswer = "";
    public string QuestionText => string.IsNullOrWhiteSpace(question.Text) ? (transcript.SelectedText.Length > 0 ? transcript.SelectedText : transcript.Text.Split('\n').LastOrDefault() ?? "") : question.Text;
    public OverlayWindow(Controller controller)
    {
        c = controller; Style = (Style)Application.Current.FindResource(typeof(Window)); Title = "Codex 面試助手"; Width = 1000; Height = 650; MinWidth = 650; MinHeight = 400; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new DockPanel { Margin = new(18) }; Content = root;
        var header = new Grid { Margin = new(0, 0, 0, 14) }; header.ColumnDefinitions.Add(new()); header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        header.Children.Add(title); var compactButton = UI.Button("精簡浮窗", () => { compact = !compact; columns.ColumnDefinitions[0].Width = new(compact ? 0 : 1, GridUnitType.Star); columns.ColumnDefinitions[1].Width = new(compact ? 0 : 14); Width = compact ? 680 : 1000; Height = compact ? 500 : 650; }); Grid.SetColumn(compactButton, 1); header.Children.Add(compactButton); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        status.Margin = new(0, 8, 0, 8); footer.Children.Add(status);
        footer.Children.Add(modelMemory);
        question.Margin = new(0, 2, 0, 10); question.ToolTip = "輸入問題；Ctrl + Enter 送出。空白時使用所選逐字稿或最後一段。"; footer.Children.Add(question);
        listen = UI.AsyncButton("開始聆聽", async () => { if (c.IsListening) await c.StopListeningAsync(); else await c.StartListeningAsync(); }, c, true);
        endMeeting = UI.AsyncButton("結束會議", c.EndMeetingAsync, c);
        send = UI.AsyncButton("提供建議", () => c.AskAsync(QuestionText), c, true); stop = UI.Button("停止生成", c.StopAnswer);
        var buttons = new WrapPanel(); foreach (var button in new[] { listen, endMeeting, send, stop, UI.Button("複製回答", () => { if (c.Answer.Length > 0) { Clipboard.SetText(c.Answer); c.SetStatus("回答已複製。"); } }), UI.AsyncButton("上傳題目截圖", UploadAsync, c), UI.AsyncButton("擷取目前螢幕", CaptureAsync, c), UI.Button("清除待轉錄", () => { c.ClearPending(); c.SetStatus("已停止聆聽並清除尚未完成的音訊片段。"); }) }) { button.Margin = new(0, 0, 8, 8); buttons.Children.Add(button); }
        footer.Children.Add(buttons);
        var controls = UI.Actions(UI.Toggle(c.Settings.AutoAnswer, v => { c.Settings.AutoAnswer = v; c.PreferencesUpdated(); }, "自動回答"), UI.Text("自動回答", 13, true), meter); controls.Margin = new(0, 6, 0, 0); footer.Children.Add(controls);
        columns.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); columns.ColumnDefinitions.Add(new() { Width = new(14) }); columns.ColumnDefinitions.Add(new() { Width = new(1.35, GridUnitType.Star) });
        answer.IsReadOnly = true; transcript.Height = answer.Height = double.NaN; transcript.VerticalContentAlignment = answer.VerticalContentAlignment = VerticalAlignment.Top;
        transcript.TextChanged += (_, _) => { if (transcript.IsKeyboardFocusWithin) { lastTranscript = transcript.Text; c.Session.Transcript = transcript.Text; } };
        var left = TextPanel("即時逐字稿", transcript); columns.Children.Add(left); var right = TextPanel("回答建議", answer); Grid.SetColumn(right, 2); columns.Children.Add(right); root.Children.Add(columns);
        question.PreviewKeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control) { e.Handled = true; await c.AskAsync(QuestionText); } };
        c.Changed += Refresh; SourceInitialized += (_, _) => ApplyPreferences(); Closed += (_, _) => { c.ClearPending(); c.StopAnswer(); c.Changed -= Refresh; }; Refresh();
    }
    private static DockPanel TextPanel(string label, TextBox text)
    {
        var panel = new DockPanel(); var heading = UI.Text(label, 14); heading.FontWeight = FontWeights.SemiBold; heading.Margin = new(0, 0, 0, 10); DockPanel.SetDock(heading, Dock.Top); panel.Children.Add(heading); panel.Children.Add(text); return panel;
    }
    public void ApplyPreferences() { Topmost = c.Settings.AlwaysOnTop; Opacity = Math.Clamp(c.Settings.OverlayOpacity, .6, 1); FontSize = c.Settings.FontSize; var result = Platform.CaptureProtection.Apply(this, c.Settings.ExcludeFromCapture); if (result.Contains("失敗") || result.Contains("不支援")) { c.ProtectionStatus = result; c.Notify(); } }
    private void Refresh()
    {
        title.Text = string.IsNullOrWhiteSpace(c.Settings.Company) ? "面試助手" : c.Settings.Company + " · " + c.Settings.Position;
        status.Text = c.Status;
        modelMemory.Text = c.ModelMemoryStatus;
        modelMemory.Visibility = modelMemory.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (lastTranscript != c.Session.Transcript) { lastTranscript = c.Session.Transcript; transcript.Text = lastTranscript; transcript.ScrollToEnd(); }
        if (lastAnswer != c.Answer) { lastAnswer = c.Answer; answer.Text = (c.CurrentQuestion.Length > 0 ? c.CurrentQuestion + "\n\n" : "") + lastAnswer; answer.ScrollToHome(); }
        listen.Content = c.IsStopping ? "完成最後轉錄中…" : c.IsListening ? "暫停聆聽" : c.IsMeetingActive ? "繼續聆聽" : "開始聆聽";
        listen.IsEnabled = !c.IsStopping && !c.IsEndingMeeting;
        endMeeting.IsEnabled = c.IsMeetingActive && !c.IsStopping && !c.IsEndingMeeting;
        send.IsEnabled = !c.IsAnswering; stop.IsEnabled = c.IsAnswering; meter.Value = c.AudioLevel;
    }
    private async Task UploadAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "題目截圖|*.png;*.jpg;*.jpeg;*.webp" };
        if (dialog.ShowDialog(this) == true) await c.AskAsync(QuestionText, dialog.FileName);
    }
    private async Task CaptureAsync()
    {
        var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle);
        var folder = Path.Combine(c.Store.Root, "temporary-images"); Directory.CreateDirectory(folder); var path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".png");
        Hide();
        try
        {
            await Task.Delay(180);
            using (var bitmap = new System.Drawing.Bitmap(screen.Bounds.Width, screen.Bounds.Height))
            { using var graphics = System.Drawing.Graphics.FromImage(bitmap); graphics.CopyFromScreen(screen.Bounds.Location, System.Drawing.Point.Empty, screen.Bounds.Size); bitmap.Save(path, ImageFormat.Png); }
            Show(); await c.AskAsync(QuestionText, path);
        }
        finally { Show(); if (File.Exists(path)) File.Delete(path); }
    }
}
