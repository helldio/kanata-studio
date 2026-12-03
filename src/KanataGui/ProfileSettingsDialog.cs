using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using KanataGui.Core;

namespace KanataGui;

internal sealed class ProfileSettingsDialog : StudioDialog
{
    private sealed record Choice(string Label, string? Value, bool IsNative = false)
    {
        public override string ToString() => Label;
    }

    private const string AllGroups = "All categories";
    private Keymap _source;
    private IReadOnlyDictionary<string, string> _options;
    private ProfileSetting[] _settings = [];
    private readonly Dictionary<string, string?> _edits = new(StringComparer.Ordinal);
    private readonly TextBox _search = new() { Name = "SearchSettings" };
    private readonly ComboBox _category = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _configured = new() { Content = "In this profile" };
    private readonly ListBox _list = new() { Name = "SettingsList" };
    private readonly StackPanel _detail = new() { Spacing = 10 };
    private readonly TextBlock _error = new()
    {
        Foreground = StudioTheme.Brush("Danger"), TextWrapping = TextWrapping.Wrap, IsVisible = false
    };
    public Keymap Document { get; private set; }

    private readonly string? _executable;
    private readonly string? _profilePath;
    private readonly IKanataRuntimeService? _runtime;

    public ProfileSettingsDialog(Keymap document, string? executable = null, string? profilePath = null, IKanataRuntimeService? runtime = null)
    {
        _source = Document = document;
        _executable = executable;
        _profilePath = profilePath;
        _runtime = runtime;
        _options = document.ConfigOptions();
        Title = "Profile Settings";
        Width = 800;
        Height = 590;
        MinWidth = 540;
        MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _list.ItemTemplate = new FuncDataTemplate<ProfileSetting>((setting, _) => new TextBlock
        {
            Text = setting?.Label, TextTrimming = TextTrimming.CharacterEllipsis
        });
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(_search, "Search settings");
        AutomationProperties.SetName(_category, "Setting category");
        AutomationProperties.SetName(_list, "Profile settings");
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(20) };
        Content = layout;
        var workspace = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,3*"), ColumnSpacing = 16 };
        layout.Children.Add(workspace);
        var browser = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"), RowSpacing = 8 };
        workspace.Children.Add(browser);
        var searchField = new StackPanel { Spacing = 4 };
        searchField.Children.Add(new Label { Content = "Search settings", Target = _search, Padding = new Thickness(0) });
        searchField.Children.Add(_search);
        browser.Children.Add(searchField);
        Grid.SetRow(_category, 1);
        browser.Children.Add(_category);
        Grid.SetRow(_configured, 2);
        browser.Children.Add(_configured);
        Grid.SetRow(_list, 3);
        browser.Children.Add(_list);

        var detailScroll = new ScrollViewer { Content = _detail, Padding = new Thickness(18, 0, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var detailShell = new Border { BorderBrush = StudioTheme.Brush("Line"), BorderThickness = new Thickness(1, 0, 0, 0), Child = detailScroll };
        Grid.SetColumn(detailShell, 1);
        workspace.Children.Add(detailShell);

        var footer = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Spacing = 8 };
        Grid.SetRow(footer, 1);
        layout.Children.Add(footer);
        footer.Children.Add(_error);
        var actions = new DockPanel();
        footer.Children.Add(actions);
        var source = new Button { Content = "Edit profile source\u2026", Name = "EditProfileSource" };
        DockPanel.SetDock(source, Dock.Left);
        actions.Children.Add(source);
        source.Click += async (_, _) => await EditSourceAsync();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(buttons);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true });
        var apply = new Button { Content = "_Apply", IsDefault = true, Classes = { "accent" } };
        ToolTip.SetTip(apply, "Keep changes in the editor");
        buttons.Children.Add(apply);
        apply.Click += (_, _) =>
        {
            if (!TryBuildDraft(out var draft)) return;
            Document = draft.Text == Document.Text ? Document : draft;
            Close(true);
        };

        _search.TextChanged += (_, _) => Filter();
        _search.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            _list.Focus();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        _category.SelectionChanged += (_, _) => Filter();
        _configured.IsCheckedChanged += (_, _) => Filter();
        _list.SelectionChanged += (_, _) => ShowSetting();
        ReloadCatalog();
        Opened += (_, _) => _search.Focus();
    }

    private void ReloadCatalog()
    {
        var selected = (_list.SelectedItem as ProfileSetting)?.Key;
        var group = _category.SelectedItem as string;
        var known = ProfileSettingCatalog.Settings.Select(setting => setting.Key).ToHashSet(StringComparer.Ordinal);
        _settings = [.. ProfileSettingCatalog.Settings, .. _options.Keys.Where(key => !known.Contains(key))
            .Order(StringComparer.Ordinal).Select(key => new ProfileSetting("Other", key, key,
                "Edit the native value as one Kanata expression."))];
        string[] categories = [AllGroups, .. _settings.Select(setting => setting.Group).Distinct()];
        _category.ItemsSource = categories;
        _category.SelectedItem = categories.Contains(group) ? group : AllGroups;
        Filter(selected);
    }

    private void Filter(string? selected = null)
    {
        selected ??= (_list.SelectedItem as ProfileSetting)?.Key;
        var terms = (_search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        string group = _category.SelectedItem as string ?? AllGroups;
        var settings = _settings.Where(setting =>
            (group == AllGroups || setting.Group == group) &&
            (_configured.IsChecked != true || Value(setting.Key) != null) &&
            terms.All(term => Matches(setting.Key, term) || Matches(setting.Group, term)
                || Matches(setting.Label, term) || Matches(setting.Help, term)))
            .ToArray();
        _list.ItemsSource = settings;
        _list.SelectedItem = settings.FirstOrDefault(setting => setting.Key == selected) ?? settings.FirstOrDefault();
        ShowSetting();
    }

    private static bool Matches(string value, string term) => value.Contains(term, StringComparison.OrdinalIgnoreCase);

    private string? Value(string key) => _edits.TryGetValue(key, out var draft) ? draft : _options.GetValueOrDefault(key);

    private void SetValue(string key, string? value)
    {
        if (value == _options.GetValueOrDefault(key)) _edits.Remove(key);
        else _edits[key] = value;
        _error.IsVisible = false;
    }

    private void ShowSetting()
    {
        _detail.Children.Clear();
        if (_list.SelectedItem is not ProfileSetting setting)
        {
            _detail.Children.Add(new TextBlock { Text = "No settings match the current filters.", TextWrapping = TextWrapping.Wrap });
            return;
        }

        _detail.Children.Add(new TextBlock { Text = setting.Label, FontSize = 23, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        _detail.Children.Add(new TextBlock
        {
            Text = $"{setting.Group}  \u00b7  {setting.Key}", Foreground = StudioTheme.Brush("Muted"),
            TextWrapping = TextWrapping.Wrap
        });
        _detail.Children.Add(new TextBlock { Text = setting.Help, TextWrapping = TextWrapping.Wrap });

        string? value = Value(setting.Key);
        var input = new TextBox
        {
            Name = "SettingValue", Text = value, AcceptsReturn = setting.Minimum == null,
            TextWrapping = TextWrapping.Wrap, MaxHeight = 160, NewLine = _source.Newline,
            FontFamily = new FontFamily("monospace"), Watermark = "Kanata default"
        };
        AutomationProperties.SetName(input, setting.Label + " value");
        input.TextChanged += (_, _) =>
        {
            if (input.IsEffectivelyVisible) SetValue(setting.Key, ReadInput(input));
        };

        var nativeField = new StackPanel { Spacing = 6 };
        nativeField.Children.Add(input);
        if (setting.Example is { } example)
            nativeField.Children.Add(new TextBlock
            {
                Text = $"Example  \u00b7  {example}", Foreground = StudioTheme.Brush("Muted"), TextWrapping = TextWrapping.Wrap
            });

        if (setting.Choices is { } options)
        {
            var choices = new List<Choice> { new("Kanata default", null) };
            choices.AddRange(options.Select(option => new Choice(option.Label, option.Value)));
            string? normalized = NormalizeChoice(value, options);
            var current = choices.FirstOrDefault(choice => choice.Value == normalized);
            if (current == null || setting.Example != null)
            {
                var custom = new Choice("Native value", null, IsNative: true);
                choices.Add(custom);
                current ??= custom;
            }
            var selector = new ComboBox { Name = "SettingChoices", ItemsSource = choices,
                SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(selector, setting.Label);
            nativeField.IsVisible = current.IsNative;
            selector.SelectionChanged += (_, _) =>
            {
                if (selector.SelectedItem is not Choice choice) return;
                nativeField.IsVisible = choice.IsNative;
                if (choice.IsNative)
                {
                    SetValue(setting.Key, ReadInput(input));
                    input.Focus();
                }
                else
                {
                    string? original = _options.GetValueOrDefault(setting.Key);
                    SetValue(setting.Key, NormalizeChoice(original, options) == choice.Value ? original : choice.Value);
                }
            };
            _detail.Children.Add(selector);
        }
        else
        {
            var reset = new Button { Content = "Use Kanata default" };
            reset.Click += (_, _) =>
            {
                input.Clear();
                SetValue(setting.Key, null);
            };
            _detail.Children.Add(nativeField);
            _detail.Children.Add(reset);
            return;
        }
        _detail.Children.Add(nativeField);
    }

    private static string? ReadInput(TextBox input) =>
        string.IsNullOrWhiteSpace(input.Text) ? null : input.Text.Trim();

    private static string? NormalizeChoice(string? value, (string Label, string? Value)[] options)
    {
        var normalized = value?.Trim('"');
        if (options is [(_, "yes"), (_, "no")])
            normalized = normalized?.ToLowerInvariant() switch
            {
                "yes" or "true" or "1" => "yes",
                "no" or "false" or "0" => "no",
                _ => normalized
            };
        return normalized;
    }

    private bool TryBuildDraft(out Keymap draft)
    {
        draft = _source;
        foreach (var setting in _settings)
        {
            if (!_edits.TryGetValue(setting.Key, out var value)) continue;
            try
            {
                if (value != null && setting.Minimum is int minimum &&
                    (!ushort.TryParse(value.Trim('"'), NumberStyles.None, CultureInfo.InvariantCulture, out ushort number) || number < minimum))
                    throw new FormatException($"Enter a whole number from {minimum} to {ushort.MaxValue}, or use the Kanata default.");
                draft = draft.SetConfigOption(setting.Key, value);
            }
            catch (FormatException ex)
            {
                if ((_list.SelectedItem as ProfileSetting)?.Key != setting.Key)
                {
                    _category.SelectedItem = AllGroups;
                    _configured.IsChecked = false;
                    _search.Text = setting.Key;
                    Filter(setting.Key);
                }
                _error.Text = $"{setting.Label} \u2014 {ex.Message}";
                _error.IsVisible = true;
                return false;
            }
        }
        return true;
    }

    private async Task EditSourceAsync()
    {
        if (!TryBuildDraft(out var draft)) return;
        var dialog = new NativeProfileDialog(draft, _executable, _profilePath, _runtime);
        if (!await dialog.ShowDialog<bool>(this)) return;
        _source = dialog.Document;
        _options = _source.ConfigOptions();
        _edits.Clear();
        _error.IsVisible = false;
        ReloadCatalog();
    }
}
