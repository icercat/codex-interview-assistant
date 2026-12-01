using System.Windows.Threading;

namespace InterviewAssistant.Desktop.Views;

internal sealed class AnswerHistoryView : DockPanel
{
    private readonly TextBox history = UI.Input("", _ => { }, "Codex 回答紀錄", multiline: true);
    private readonly TextBlock state = UI.Text("", 13, true);
    private SessionRecord? session;
    private TurnRecord? first;
    private int count;

    public AnswerHistoryView()
    {
        var header = new DockPanel { Margin = new(0, 0, 0, 8) };
        var latest = UI.Button("跳到最新", () =>
        {
            history.Select(history.Text.Length, 0);
            history.ScrollToEnd();
        });
        SetDock(latest, Dock.Right);
        header.Children.Add(latest);
        var title = UI.Text("回答紀錄", 14);
        title.FontWeight = FontWeights.SemiBold;
        header.Children.Add(title);
        SetDock(header, Dock.Top);
        Children.Add(header);
        SetDock(state, Dock.Top);
        state.Margin = new(0, 0, 0, 6);
        Children.Add(state);
        history.IsReadOnly = true;
        history.Height = double.NaN;
        history.VerticalContentAlignment = VerticalAlignment.Top;
        Children.Add(history);
    }

    public void Refresh(SessionRecord current, bool isAnswering)
    {
        state.Text = isAnswering ? "Codex 正在生成新回答…" :
            current.Turns.Count == 0 ? "輸入問題後，回答會留在這裡。" : "往上捲動可查看先前的回答。";
        var newSession = !ReferenceEquals(current, session);
        var currentFirst = current.Turns.FirstOrDefault();
        var rebuild = newSession || !ReferenceEquals(first, currentFirst) || count > current.Turns.Count;
        if (!rebuild && count == current.Turns.Count) return;

        var offset = history.VerticalOffset;
        var followLatest = newSession || history.ExtentHeight - history.ViewportHeight - offset <= 24;
        var selection = (history.SelectionStart, history.SelectionLength);
        if (rebuild)
        {
            history.Text = Format(current.Turns);
        }
        else
        {
            history.AppendText("\n\n────────────────\n\n" + Format(current.Turns.Skip(count)));
            history.Select(selection.SelectionStart, selection.SelectionLength);
        }

        session = current;
        first = currentFirst;
        count = current.Turns.Count;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (!ReferenceEquals(session, current)) return;
            if (followLatest) history.ScrollToEnd();
            else history.ScrollToVerticalOffset(offset);
        }, DispatcherPriority.Loaded);
    }

    public bool Copy(SessionRecord current)
    {
        var text = history.SelectionLength > 0 ? history.SelectedText : current.Turns.LastOrDefault()?.Answer;
        if (string.IsNullOrWhiteSpace(text)) return false;
        Clipboard.SetText(text);
        return true;
    }

    private static string Format(IEnumerable<TurnRecord> turns) =>
        string.Join("\n\n────────────────\n\n", turns.Select(turn => $"問題：{turn.Question}\n\n{turn.Answer}"));
}
