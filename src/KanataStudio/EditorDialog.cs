using Avalonia;
using Avalonia.Layout;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using KanataStudio.Core;

namespace KanataStudio;

// All edits, including nested quick-created aliases, belong to this modal draft.
public abstract class EditorDialog : StudioDialog
{
    protected StackPanel Body { get; } = new();
    protected WrapPanel Modes { get; } = new();
    protected string? BeforeAlias { get; }
    public Keymap Document { get; protected set; }
    public string Result { get; private set; } = "";
    private readonly TextBox _expression = new() { Name = "KanataExpression", AcceptsReturn = true,
        FontFamily = new FontFamily("monospace"), TextWrapping = TextWrapping.Wrap, MinHeight = 40, MaxHeight = 130 };
    private readonly TextBlock _error = new() { Name = "DraftError", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _nativeNotice = new() { IsVisible = false, FontSize = 12,
        Text = "Native expression edited. Changing a visual control regenerates this field.", TextWrapping = TextWrapping.Wrap };
    private readonly Button _apply = new() { Content = "_Apply", IsDefault = true };
    private Func<string>? _generate;
    private bool _writingExpression;
    private bool _nativeDraft;
    private string _generatedText = "";

    protected EditorDialog(string title, Keymap document, string? beforeAlias = null)
    {
        Title = title;
        _error.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("Danger"));
        _nativeNotice.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("Muted"));
        Document = document;
        BeforeAlias = beforeAlias;
        Width = 780;
        Height = 660;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var layout = new DockPanel { Margin = new Thickness(18) };
        Content = layout;
        DockPanel.SetDock(Modes, Dock.Top);
        layout.Children.Add(Modes);
        var bottom = new StackPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        layout.Children.Add(bottom);
        bottom.Children.Add(new Expander { Header = "Kanata expression", Content = _expression,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0,8,0,4) });
        ToolTip.SetTip(_expression, "Edit the native expression directly. Changing a visual control regenerates this field.");
        _expression.TextChanged += (_, _) =>
        {
            if (_writingExpression || _generate == null || !_nativeDraft && (_expression.Text ?? "") == _generatedText) return;
            _nativeDraft = true;
            _nativeNotice.IsVisible = (_expression.Text ?? "") != _generatedText;
            ValidateDraft();
        };
        bottom.Children.Add(_nativeNotice);
        bottom.Children.Add(_error);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        bottom.Children.Add(actions);
        actions.Children.Add(_apply);
        actions.Children.Add(new Button { Content = "Cancel", IsCancel = true });
        _apply.Click += (_, _) =>
        {
            if (_nativeDraft || (_expression.Text ?? "") != _generatedText) ValidateDraft();
            else Refresh();
            if (!_apply.IsEnabled) return;
            try { Commit(); Close(true); }
            catch (FormatException ex) { _error.Text = ex.Message; }
        };
        layout.Children.Add(new ScrollViewer { Content = Body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    protected virtual void Commit() { }
    protected virtual string ValidateExpression(string expression) => NativeAction.Single(expression);

    private void ValidateDraft()
    {
        try
        {
            Result = ValidateExpression(_expression.Text ?? "");
            _error.Text = "";
            _apply.IsEnabled = true;
        }
        catch (FormatException ex)
        {
            Result = "";
            _error.Text = ex.Message;
            _apply.IsEnabled = false;
        }
    }

    protected void Generate(Func<string> generate)
    {
        _generate = generate;
        Refresh();
    }

    protected void Refresh()
    {
        if (_generate == null) return;
        _nativeDraft = false;
        _nativeNotice.IsVisible = false;
        _writingExpression = true;
        try
        {
            _generatedText = _generate();
            _expression.Text = _generatedText;
            ValidateDraft();
        }
        catch (FormatException ex)
        {
            Result = "";
            _generatedText = "";
            _expression.Clear();
            _error.Text = ex.Message;
            _apply.IsEnabled = false;
        }
        finally { _writingExpression = false; }
    }

    protected static void Label(Panel panel, string text) =>
        panel.Children.Add(new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0,9,0,4) });

    internal static Button Command(Panel panel, string caption, Action execute)
    {
        var button = new Button { Content = caption };
        button.Click += (_, _) => execute();
        panel.Children.Add(button);
        return button;
    }

    protected Func<string> Number(Panel panel, string caption, string initial, int max = ushort.MaxValue)
    {
        Label(panel, caption);
        var row = new WrapPanel();
        panel.Children.Add(row);
        var box = new TextBox { Text = initial, Width = 78, Padding = new Thickness(5) };
        row.Children.Add(box);
        void Step(int delta)
        {
            int.TryParse(box.Text ?? "", out var value);
            box.Text = Math.Clamp((long)value + delta, 1, max).ToString();
        }
        Command(row, "−", () => Step(-1));
        Command(row, "+", () => Step(1));
        box.TextChanged += (_, _) => Refresh();
        return () => NativeAction.Positive(box.Text ?? "", max);
    }

    protected Func<string> Segment(Panel panel, string caption, string[] options, string selected,
        Action<string>? changed = null, Func<string, string>? display = null)
    {
        Label(panel, caption);
        var row = new WrapPanel();
        panel.Children.Add(row);
        string group = Guid.NewGuid().ToString();
        foreach (var option in options)
        {
            var pill = new RadioButton { Content = display?.Invoke(option) ?? option, GroupName = group,
                IsChecked = option == selected, Margin = new Thickness(0,3,14,3) };
            pill.IsCheckedChanged += (_, _) =>
            {
                if (pill.IsChecked != true) return;
                selected = option;
                changed?.Invoke(option);
                Refresh();
            };
            row.Children.Add(pill);
        }
        return () => selected;
    }

    protected Func<string> Layer(Panel panel, string initial)
    {
        var selector = new ComboBox { MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var name in Document.LayerNames)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = name, Margin = new Thickness(3) });
            foreach (var role in Document.LayerRoles(name))
                row.Children.Add(new Border { Background = StudioTheme.Brush("Hover"), CornerRadius = new CornerRadius(5),
                    Margin = new Thickness(3,1,0,1), Padding = new Thickness(5,1,5,1), Child = new TextBlock { Text = role } });
            selector.Items.Add(new ComboBoxItem { Content = row, Tag = name });
        }
        selector.SelectedItem = selector.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, initial));
        selector.SelectionChanged += (_, _) => Refresh();
        panel.Children.Add(selector);
        return () => (string?)((ComboBoxItem?)selector.SelectedItem)?.Tag ?? throw new FormatException("Select a layer.");
    }

    protected Func<string> ActionField(Panel panel, string caption, string initial)
    {
        Label(panel, caption);
        var button = new Button { Content = initial, HorizontalContentAlignment = HorizontalAlignment.Left };
        panel.Children.Add(button);
        button.Click += async (_, _) =>
        {
            var picker = new ActionEditor(Document, initial, BeforeAlias);
            if (await picker.ShowDialog<bool>(this) != true) return;
            Document = picker.Document;
            button.Content = initial = picker.Result;
            Refresh();
        };
        return () => initial;
    }

    protected static Func<string[]> Chips(Panel panel, IEnumerable<(string Name, string Label)> options,
        IEnumerable<string> initial, Action changed)
    {
        var selected = initial.ToList();
        var row = new WrapPanel();
        panel.Children.Add(row);
        foreach (var (name, caption) in options)
        {
            var chip = new ToggleButton { Content = caption, IsChecked = selected.Contains(name),
                Margin = new Thickness(2), Padding = new Thickness(8,4,8,4) };
            chip.Click += (_, _) => { if (chip.IsChecked == true) selected.Add(name); else selected.Remove(name); changed(); };
            row.Children.Add(chip);
        }
        return () => selected.ToArray();
    }
}
