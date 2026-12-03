using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KanataGui.Core;
using Microsoft.Win32;

namespace KanataGui;

public partial class MainWindow : Window
{
    private Keymap _document = Keymap.Create();
    private Keymap _saved;
    private string? _path;
    private string? _engine = ProfileFiles.FindEngine();
    private bool _busy;
    private readonly LoginStartup _startup;
    private string? _loginError;
    private KanataRun? _run;
    private bool _runError;
    private bool _closeAfterStop;
    private int? _selectedKey;
    private string _log = "";
    private readonly DispatcherTimer _logTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private const string ProfileFilter = "Kanata profiles (*.kbd)|*.kbd|All files (*.*)|*.*";
    private bool Dirty => _document.Text != _saved.Text;

    public MainWindow() : this(LoginStartup.CurrentUser()) { }

    public MainWindow(LoginStartup startup) : this(startup, null) { }

    internal MainWindow(LoginStartup startup, string? engine)
    {
        _startup = startup;
        _saved = _document;
        InitializeComponent();
        _engine = engine ?? LoginStartup.Companion(_startup.Inspect().Target?.Binary, gui: false) ?? _engine;
        Preset.ItemsSource = new[] { "ANSI 60%", "ABNT2 / ISO", "75% / TKL", "Split / Ortho Grid" };
        ShowDocument(_document, null);
        _logTimer.Tick += (_, _) => RefreshLog();
        Closed += (_, _) => _logTimer.Stop();
        Activated += (_, _) => ShowLogin();
    }

    private Brush Ink(string name) => (Brush)FindResource(name);

    internal void ShowDocument(Keymap document, string? path)
    {
        _document = _saved = document;
        _path = path;
        if (_run == null) _runError = false;
        _selectedKey = null;
        Layers.ItemsSource = document.LayerNames;
        Layers.SelectedIndex = 0;
        Preset.SelectedIndex = (int)PhysicalLayout.Infer(document.Keys);
        DrawKeyboard();
        RefreshState();
        ShowLogin();
        Status.Text = "Select a key to edit its binding.";
    }

    private void RefreshState()
    {
        string name = Path.GetFileName(_path) ?? ProfileFiles.DefaultName;
        FileName.Text = name;
        FileName.ToolTip = _path;
        Title = $"{name}{(Dirty ? " *" : "")} — Kanata Studio";
        DirtyBadge.Visibility = Dirty ? Visibility.Visible : Visibility.Collapsed;
        ProfileSummary.Text = $"{_document.Keys.Count} keys   ·   {_document.LayerNames.Count} " +
            (_document.LayerNames.Count == 1 ? "layer" : "layers");
        DeleteLayerButton.IsEnabled = _document.LayerNames.Count > 1;
        CommandManager.InvalidateRequerySuggested();

        var session = _run;
        RunButton.IsEnabled = session == null;
        StopButton.IsEnabled = session != null && !session.StopRequested;
        StopButton.BorderBrush = Ink(session == null ? "Line" : "Danger");
        StopButton.Foreground = Ink(session == null ? "Muted" : "Danger");
        bool pending = session != null && (Dirty || session.DocumentText != _document.Text ||
            session.Executable != _engine || session.SourcePath != _path);
        RestartButton.IsEnabled = pending;
        RestartButton.Background = Ink(pending ? "WarningFill" : "Panel");
        RestartButton.Foreground = Ink(pending ? "Warning" : "Muted");
        RestartButton.BorderBrush = Ink(pending ? "Warning" : "Line");
        RunStatus.Text = session != null ? "Running" : _runError ? "Error" : "Stopped";
        RunStatus.Foreground = Ink(session != null ? "Success" : _runError ? "Danger" : "Muted");
        StateBadge.Background = Ink(session != null ? "RunningFill" : _runError ? "ErrorFill" : "Cap");
        string? binary = session?.Executable ?? _engine;
        EngineName.Text = binary == null ? "Select a Kanata binary in Settings" : Path.GetFileName(binary);
        EngineName.ToolTip = binary;
        LoadedPath.Text = session == null ? (_path ?? "Untitled profile") :
            $"Profile  ·  {session.SourcePath ?? "Untitled"}      Loaded snapshot  ·  {session.Snapshot}";
        LoadedPath.ToolTip = LoadedPath.Text;
    }

    private void WindowResized(object sender, SizeChangedEventArgs e)
    {
        if (RuntimeGroup == null) return;
        bool narrow = ActualWidth < 810;
        bool stacked = ActualWidth < 1170;
        Grid.SetRow(DefinitionsGroup, narrow ? 1 : 0);
        Grid.SetColumn(DefinitionsGroup, narrow ? 0 : 1);
        Grid.SetColumnSpan(DefinitionsGroup, narrow ? 3 : stacked ? 2 : 1);
        Grid.SetRow(RuntimeGroup, narrow ? 2 : stacked ? 1 : 0);
        Grid.SetColumn(RuntimeGroup, stacked ? 0 : 2);
        Grid.SetColumnSpan(RuntimeGroup, stacked ? 3 : 1);
        DefinitionsDivider.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        RuntimeDivider.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;
    }

    private void LayerChanged(object sender, SelectionChangedEventArgs e) => DrawKeyboard();
    private void PresetChanged(object sender, SelectionChangedEventArgs e) => DrawKeyboard();

    private void DrawKeyboard()
    {
        int layer = Layers.SelectedIndex;
        if (Keyboard == null) return;
        Keyboard.Children.Clear();
        if (layer < 0 || layer >= _document.LayerNames.Count || Preset.SelectedIndex < 0) return;
        int savedLayer = _saved.LayerNames.ToList().IndexOf(_document.LayerNames[layer]);
        const double unit = 62;
        bool custom = false;
        foreach (var group in PhysicalLayout.Arrange(_document.Keys, (LayoutPreset)Preset.SelectedIndex))
        {
            if (group.IsCustom && !custom)
            {
                Keyboard.Children.Add(new TextBlock { Text = "Custom keys", Foreground = Ink("Muted"),
                    FontSize = 12, Margin = new Thickness(2,10,0,3) });
                custom = true;
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            double edge = 0;
            foreach (var placement in group.Keys)
            {
                int index = placement.Index;
                string source = _document.Keys[index].Name;
                string binding = _document.Binding(layer, index);
                string? badge = _document.BindingBadge(binding);
                bool modified = savedLayer < 0 || binding != _saved.Binding(savedLayer, index);
                var grid = new Grid();
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition());
                var top = new DockPanel();
                if (badge != null)
                {
                    var marker = new Border { Background = Ink(badge), CornerRadius = new CornerRadius(3), Padding = new Thickness(3,0,3,0),
                        Child = new TextBlock { Text = badge, FontSize = 9, FontWeight = FontWeights.Bold, Foreground = Ink("Surface") } };
                    DockPanel.SetDock(marker, Dock.Right);
                    top.Children.Add(marker);
                }
                top.Children.Add(new TextBlock { Text = source, FontSize = 11, Foreground = Ink("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
                grid.Children.Add(top);
                string label = KeycapLabel(binding);
                var action = new TextBlock { Text = label, FontSize = 14, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center,
                    Foreground = Ink(modified ? "Warning" : "Ink"), VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetRow(action, 1);
                grid.Children.Add(action);
                var button = new Button { Style = (Style)FindResource("Keycap"), Content = grid,
                    Width = placement.Width * unit - 4, Height = 60, Tag = index,
                    Margin = new Thickness(2 + Math.Max(0, placement.Left - edge) * unit,2,2,2), ToolTip = $"{source} → {binding}" };
                if (modified || index == _selectedKey) button.BorderBrush = Ink(index == _selectedKey ? "Accent" : "Warning");
                AutomationProperties.SetName(button, $"{source} → {binding}");
                button.Click += (_, _) =>
                {
                    _selectedKey = index;
                    var dialog = new BindingDialog(_document, layer, index) { Owner = this };
                    if (dialog.ShowDialog() == true)
                    {
                        Status.Text = $"Assigned {source} on layer {dialog.Document.LayerNames[layer]}.";
                        ApplyBindingEdits(dialog.Document);
                    }
                    DrawKeyboard();
                    RefreshState();
                    Keyboard.Children.OfType<StackPanel>().SelectMany(r => r.Children.OfType<Button>())
                        .FirstOrDefault(b => Equals(b.Tag, index))?.Focus();
                };
                row.Children.Add(button);
                edge = placement.Left + placement.Width;
            }
            Keyboard.Children.Add(row);
        }
    }

    private static string KeycapLabel(string binding)
    {
        if (!binding.StartsWith('(')) return binding;
        var parts = NativeAction.Parts(binding);
        return parts switch
        {
            ["layer-toggle" or "layer-switch" or "layer-while-held", var layer] => layer,
            [var tapHold, _, _, var tap, var hold, ..] when tapHold.StartsWith("tap-hold", StringComparison.Ordinal) => $"{tap} / {hold}",
            ["tap-dance" or "tap-dance-eager", _, var taps] => string.Join(" · ", NativeAction.Parts(taps)),
            ["macro" or "macro-release-cancel", ..] => string.Join(" ", parts.Skip(1)),
            ["fork", var normal, var alternate, _] => $"{normal} / {alternate}",
            _ => parts.FirstOrDefault() ?? binding
        };
    }

    private bool CanDiscard() => !Dirty ||
        MessageBox.Show(this, "Discard the unsaved edits to this profile?", "Unsaved changes",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (_closeAfterStop && _run == null) return;
        if (_busy || !CanDiscard()) { e.Cancel = true; return; }
        if (_run == null) return;
        e.Cancel = true;
        try
        {
            _run.Stop();
            _closeAfterStop = true;
            SetBusy(true);
        }
        catch (Exception ex) { ShowError("Stop failed", ex.Message); }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        ToolbarGrid.IsEnabled = !busy;
        EditorArea.IsEnabled = !busy;
        CommandManager.InvalidateRequerySuggested();
    }

    private void ManageLayer(object sender, RoutedEventArgs e)
    {
        var operation = Enum.Parse<LayerOperation>((string)((Button)sender).Tag);
        var dialog = new AddLayerDialog(_document, Layers.SelectedIndex, operation) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _document = dialog.Document;
        Layers.ItemsSource = _document.LayerNames;
        Layers.SelectedIndex = dialog.SelectedLayer;
        DrawKeyboard();
        RefreshState();
        Status.Text = $"Selected layer {Layers.SelectedItem}.";
    }

    private void EditDefinitions(object sender, RoutedEventArgs e)
    {
        try
        {
            var group = Enum.Parse<DefinitionGroup>((string)((Button)sender).Tag);
            var editor = new ProfileEditors(_document, group) { Owner = this };
            if (editor.ShowDialog() != true) return;
            ApplyBindingEdits(editor.Document);
            DrawKeyboard();
            RefreshState();
        }
        catch (FormatException ex) { ShowError("Cannot edit definitions", ex.Message); }
    }

    private void CanSave(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = !_busy && (_path == null || Dirty);
    private void CanOperate(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = !_busy;

    private void NewProfile(object sender, ExecutedRoutedEventArgs e)
    {
        if (CanDiscard()) ShowDocument(Keymap.Create(), null);
    }

    private async void OpenProfile(object sender, ExecutedRoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = ProfileFilter, Title = "Open a Kanata profile" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var opened = ProfileFiles.Open(dialog.FileName);
            if (!CanDiscard()) return;
            ShowDocument(opened, dialog.FileName);
            SetBusy(true);
            try { await SyncLoginAsync(); }
            finally { SetBusy(false); }
        }
        catch (Exception ex) { ShowError("Open failed", ex.Message); }
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        var menu = SettingsButton.ContextMenu!;
        menu.PlacementTarget = SettingsButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void EditProfileSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new ProfileSettingsDialog(_document) { Owner = this };
        if (dialog.ShowDialog() != true || ReferenceEquals(_document, dialog.Document)) return;
        _document = dialog.Document;
        RefreshState();
        Status.Text = _document.WindowsAltGr is { } mode
            ? $"Windows AltGr handling set to {mode}."
            : "Windows AltGr handling reset to the Kanata default.";
    }

    private void ApplyBindingEdits(Keymap edited)
    {
        if (OperatingSystem.IsWindows() && edited.WindowsAltGr == null)
        {
            int key = edited.Keys.ToList().FindIndex(source => IsRightAlt(source.Name));
            if (key >= 0 && Enumerable.Range(0, edited.LayerNames.Count).Any(layer =>
            {
                string action = edited.Binding(layer, key);
                return action != _document.Binding(layer, key) &&
                    action is not ("_" or "use-defsrc") && !IsRightAlt(action);
            }))
            {
                edited = edited.SetWindowsAltGr(Keymap.CancelLctlPress);
                Status.Text = "Enabled windows-altgr cancel-lctl-press for the AltGr remap.";
            }
        }
        _document = edited;
    }

    private static bool IsRightAlt(string name) => name is "ralt" or "altgr" or "AltRight" or "⎇›" or "⌥›" or "⇮";

    private async void SelectEngine(object sender, RoutedEventArgs e)
    {
        if (!BrowseEngine()) return;
        SetBusy(true);
        try { await SyncLoginAsync(useRegisteredProfile: true); }
        finally { SetBusy(false); }
    }

    private void EditStartup(object sender, RoutedEventArgs e)
    {
        var dialog = new LoginDialog(_startup, _path, LoginStartup.Companion(_engine, gui: true)) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _engine = LoginStartup.Companion(dialog.Binary, gui: false) ?? _engine;
            _loginError = null;
            RefreshState();
        }
        ShowLogin();
    }

    private async Task SyncLoginAsync(bool useRegisteredProfile = false)
    {
        _loginError = null;
        try { await _startup.FollowSelectionAsync(_engine, _path, useRegisteredProfile); }
        catch (Exception ex) { _loginError = ex.Message; ShowError("Login startup update failed", ex.Message); }
        ShowLogin();
    }

    private void ShowLogin()
    {
        var status = _startup.Inspect();
        LoginStatus.Text = _loginError == null ? $"Login startup  ·  {status.State}" :
            "Login startup  ·  Misconfigured  ·  " + _loginError;
        if (status.Target != null) LoginStatus.Text += $"  ·  {status.Target.Profile}";
        LoginStatus.ToolTip = status.Detail;
    }

    private bool BrowseEngine()
    {
        var dialog = new OpenFileDialog { Filter = "Executables (*.exe)|*.exe", Title = "Select the Kanata TTY executable" };
        if (dialog.ShowDialog(this) != true) return false;
        if (Path.GetFileName(dialog.FileName).Contains("_gui_", StringComparison.OrdinalIgnoreCase))
        {
            var tty = LoginStartup.Companion(dialog.FileName, gui: false);
            if (tty == null) { ShowError("Missing TTY executable", "Install or select the matching Kanata TTY build."); return false; }
            _engine = tty;
        }
        else _engine = dialog.FileName;
        RefreshState();
        return true;
    }

    private async void SaveProfile(object sender, ExecutedRoutedEventArgs e) => await WriteProfileAsync(export: false);
    private async void ExportProfile(object sender, ExecutedRoutedEventArgs e) => await WriteProfileAsync(export: true);

    private async Task WriteProfileAsync(bool export)
    {
        if (_busy || _engine == null && !BrowseEngine()) return;
        bool chooseDestination = export || _path == null;
        string destination = _path ?? "";
        bool overwrite = false;
        if (chooseDestination)
        {
            var dialog = new SaveFileDialog { Filter = ProfileFilter, DefaultExt = ".kbd", OverwritePrompt = false,
                Title = export ? "Export profile" : "Save profile", InitialDirectory = Path.GetDirectoryName(_path) ?? "",
                FileName = Path.GetFileName(_path) ?? ProfileFiles.DefaultName };
            if (dialog.ShowDialog(this) != true) return;
            destination = dialog.FileName;
            overwrite = File.Exists(destination);
            if (overwrite && MessageBox.Show(this, $"Replace the existing file?\n\n{destination}", dialog.Title,
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        }
        SetBusy(true);
        Status.Text = "Checking the profile with Kanata…";
        try
        {
            var result = chooseDestination
                ? await ProfileFiles.ExportAsync(_document, destination, _engine!, overwrite)
                : await ProfileFiles.SaveAsync(_document, destination, _engine!, _saved.Text);
            if (result.ExitCode != 0)
            {
                ShowError("Validation failed", $"Kanata exited with code {result.ExitCode}.\n{result.Diagnostics}");
                return;
            }
            AppendLog($"Validated {destination} (exit 0)\n{result.Diagnostics}");
            _path = destination;
            _saved = _document;
            DrawKeyboard();
            RefreshState();
            Status.Text = $"{(export ? "Exported" : "Saved")} {destination}";
            await SyncLoginAsync();
        }
        catch (Exception ex) { ShowError(export ? "Export failed" : "Save failed", ex.Message); }
        finally { SetBusy(false); }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || e.Key != Key.F5 || _busy) return;
        var modifiers = System.Windows.Input.Keyboard.Modifiers;
        if (modifiers == ModifierKeys.None && RunButton.IsEnabled) RunClicked(this, e);
        else if (modifiers == ModifierKeys.Control && RestartButton.IsEnabled) RestartClicked(this, e);
        else if (modifiers == ModifierKeys.Shift && StopButton.IsEnabled) StopClicked(this, e);
        else return;
        e.Handled = true;
    }

    private async void RunClicked(object sender, RoutedEventArgs e)
    {
        if (_busy || _run != null || _engine == null && !BrowseEngine()) return;
        await StartSessionAsync(null);
    }

    private async void RestartClicked(object sender, RoutedEventArgs e)
    {
        if (!_busy && _run != null) await StartSessionAsync(_run);
    }

    private void StopClicked(object sender, RoutedEventArgs e)
    {
        try { _run?.Stop(); RefreshState(); }
        catch (Exception ex) { ShowError("Stop failed", ex.Message); }
    }

    private async Task StartSessionAsync(KanataRun? previous)
    {
        SetBusy(true);
        Status.Text = previous == null ? "Checking the current layout…" : "Checking edits before restarting Kanata…";
        KanataRun session;
        try
        {
            session = await KanataRun.StartAsync(_document, _path, _engine!, replace: previous);
            _run = session;
            _runError = false;
            AppendLog($"Validation passed (exit 0)\n{session.ValidationLog}\nStarting {session.Executable}\n--cfg {session.Snapshot}");
            Status.Text = "Running a checked snapshot of the profile.";
            _logTimer.Start();
        }
        catch (Exception ex)
        {
            _runError = _run == null;
            ShowError(previous == null ? "Run failed" : "Restart failed", ex.Message);
            return;
        }
        finally { SetBusy(false); RefreshState(); }

        try
        {
            var result = await session.Completion;
            AppendLog($"Process exited with code {result.ExitCode}\n{result.Diagnostics}");
            if (_run != session) return;
            _runError = !session.StopRequested && result.ExitCode != 0;
            Status.Text = session.StopRequested ? "Kanata stopped." : $"Kanata exited with code {result.ExitCode}.";
            if (_runError) LogDrawer.IsExpanded = true;
        }
        catch (Exception ex)
        {
            if (_run == session) { _runError = true; ShowError("Session failed", ex.Message); }
        }
        finally
        {
            if (_run == session)
            {
                _run = null;
                _logTimer.Stop();
                RefreshState();
                RefreshLog();
                if (_closeAfterStop) await Dispatcher.InvokeAsync(Close);
            }
        }
    }

    private void AppendLog(string message)
    {
        _log += $"[{DateTime.Now:HH:mm:ss}] {message.Trim()}\n";
        if (_log.Length > 32768) _log = _log[^32768..];
        RefreshLog();
    }

    private void RefreshLog()
    {
        string text = _log + _run?.RecentOutput;
        if (LogText.Text == text) return;
        int first = LogText.GetFirstVisibleLineIndex();
        bool follow = LogText.VerticalOffset + LogText.ViewportHeight >= LogText.ExtentHeight - 1;
        LogText.Text = text;
        if (follow) LogText.ScrollToEnd();
        else if (first >= 0 && first < LogText.LineCount) LogText.ScrollToLine(first);
    }

    private void ShowError(string operation, string detail)
    {
        Status.Text = operation + ". See the process log.";
        AppendLog(operation + "\n" + detail);
        LogDrawer.IsExpanded = true;
    }
}
