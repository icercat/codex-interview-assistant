using System.Windows.Automation;
namespace InterviewAssistant.Desktop.Views;
public static class UI
{
    public static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color)!;
    public static TextBlock Text(string value, double size = 14, bool muted = false) => new() { Text = value, FontSize = size, Foreground = Brush(muted ? "#B0B0B4" : "#F2F2F5"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    public static Button Button(string title, Action action, bool primary = false)
    {
        var button = new Button { Content = title }; AutomationProperties.SetName(button, title);
        if (primary) { button.Background = Brush("#0B6BD3"); button.BorderBrush = button.Background; }
        button.Click += (_, _) => action(); return button;
    }
    public static Button AsyncButton(string title, Func<Task> action, Controller c, bool primary = false)
    {
        var b = Button(title, () => { }, primary);
        b.Click += async (_, _) => { b.IsEnabled = false; try { await action(); } catch (Exception e) { c.SetStatus(e.Message); } finally { b.IsEnabled = true; } }; return b;
    }
    public static TextBox Input(string value, Action<string> change, string name, bool multiline = false, int height = 130)
    {
        var box = new TextBox { Text = value, AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden };
        if (multiline) { box.Height = height; box.VerticalContentAlignment = VerticalAlignment.Top; }
        AutomationProperties.SetName(box, name); box.TextChanged += (_, _) => change(box.Text); return box;
    }
    public static ComboBox Choice<T>(IEnumerable<(string Label, T Value)> values, T selected, Action<T> change, string name)
    {
        var combo = new ComboBox(); AutomationProperties.SetName(combo, name);
        foreach (var (label, value) in values) { var item = new ComboBoxItem { Content = label, Tag = value }; combo.Items.Add(item); if (EqualityComparer<T>.Default.Equals(value, selected)) combo.SelectedItem = item; }
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is ComboBoxItem item) change((T)item.Tag!);
        };
        return combo;
    }
    public static CheckBox Toggle(bool value, Action<bool> change, string name)
    {
        var toggle = new CheckBox { IsChecked = value, Content = value ? "已開啟" : "已關閉", HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetName(toggle, name); toggle.Click += (_, _) => { var on = toggle.IsChecked == true; toggle.Content = on ? "已開啟" : "已關閉"; change(on); }; return toggle;
    }
    public static Border Row(string title, string description, FrameworkElement control)
    {
        var grid = new Grid { MinHeight = 62, Margin = new(0, 9, 0, 9) };
        grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) }); grid.ColumnDefinitions.Add(new() { Width = new(290) });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 20, 0) }; labels.Children.Add(Text(title));
        if (description.Length > 0) { var desc = Text(description, 12, true); desc.Margin = new(0, 5, 0, 0); labels.Children.Add(desc); }
        grid.Children.Add(labels); control.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(control, 1); grid.Children.Add(control);
        return new Border { BorderBrush = Brush("#3D3D3D"), BorderThickness = new(0, 0, 0, 1), Child = grid };
    }
    public static Border Group(string title, params UIElement[] content)
    {
        var panel = new StackPanel(); var heading = Text(title, 14); heading.FontWeight = FontWeights.SemiBold; heading.Margin = new(0, 0, 0, 8); panel.Children.Add(heading);
        foreach (var item in content) panel.Children.Add(item);
        return new Border { Background = Brush("#292929"), BorderBrush = Brush("#3B3B3B"), BorderThickness = new(1), CornerRadius = new(12), Padding = new(18, 14, 18, 10), Margin = new(0, 0, 0, 20), Child = panel };
    }
    public static StackPanel Actions(params UIElement[] elements)
    { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var e in elements) { if (e is FrameworkElement f) f.Margin = new(0, 0, 8, 0); p.Children.Add(e); } return p; }
}
