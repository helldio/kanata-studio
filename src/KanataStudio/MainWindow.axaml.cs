using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using KanataStudio.Core;

namespace KanataStudio;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType LayoutJson = new("Physical layouts") { Patterns = ["*.json"] };

    private Keymap _document = Keymap.Create();
    private Keymap _saved;
    private string? _path;
    private string? _engine;
    private readonly IKanataRuntimeService _runtime;
    private readonly PhysicalLayoutCatalog _layouts;
    private bool _busy;
    private readonly LoginStartup _startup;
    private string? _loginError;
    private KanataRun? _run;
    private bool _runError;
    private bool _closeAfterStop;
    private bool _confirmingClose;
    private int? _selectedKey;
    private string _log = "";
    private readonly DispatcherTimer _logTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool Dirty => _document.Text != _saved.Text;

    public MainWindow() : this(LoginStartup.CurrentUser()) { }

    public MainWindow(LoginStartup startup) : this(startup, null) { }

    internal MainWindow(LoginStartup startup, string? engine, IKanataRuntimeService? runtime = null,
        PhysicalLayoutCatalog? layouts = null)
    {
        _startup = startup;
        _runtime = runtime ?? KanataRuntimeService.Current;
        _layouts = layouts ?? new(Path.Combine(AppContext.BaseDirectory, "layouts"), UserLayoutsDirectory());
        _saved = _document;
        InitializeComponent();
        var registered = _startup.Inspect().Target?.Binary;
        _engine = engine ?? (OperatingSystem.IsWindows() ? LoginStartup.Companion(registered, gui: false) : registered)
            ?? _runtime.FindExecutable();
        AddHandler(KeyDownEvent, HandleShortcuts, RoutingStrategies.Tunnel);
        var catalog = _layouts.Load();
        Preset.ItemsSource = catalog.Layouts;
        ShowDocument(_document, null);
        if (catalog.Diagnostics.Count > 0) Status.Text = string.Join(Environment.NewLine, catalog.Diagnostics);
        _logTimer.Tick += (_, _) => RefreshLog();
        Closed += (_, _) => _logTimer.Stop();
        Activated += (_, _) => ShowLogin();
    }

    private static IBrush Ink(string name) => StudioTheme.Brush(name);

    internal void ShowDocument(Keymap document, string? path)
    {
        _document = _saved = document;
        _path = path;
        if (_run == null) _runError = false;
        _selectedKey = null;
        Layers.ItemsSource = document.LayerNames;
        Layers.SelectedIndex = 0;
        SelectInferredPreset();
        DrawKeyboard();
        RefreshInspector();
        RefreshState();
        ShowLogin();
        Status.Text = "";
    }

    private void RefreshState()
    {
        string name = Path.GetFileName(_path) ?? ProfileFiles.DefaultName;
        FileName.Text = name;
        ToolTip.SetTip(FileName, _path);
        Title = $"{name}{(Dirty ? " *" : "")} — Kanata Studio";
        DirtyBadge.IsVisible = Dirty;
        ProfileSummary.Text = $"{_document.Keys.Count} keys   ·   {_document.LayerNames.Count} " +
            (_document.LayerNames.Count == 1 ? "layer" : "layers");
        DeleteLayerButton.IsEnabled = _document.LayerNames.Count > 1;
        SaveButton.IsEnabled = !_busy && (_path == null || Dirty);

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
        ToolTip.SetTip(EngineName, binary);
        LoadedPath.Text = session == null ? (_path ?? "Untitled profile") :
            $"Profile  ·  {session.SourcePath ?? "Untitled"}      Loaded snapshot  ·  {session.Snapshot}";
        ToolTip.SetTip(LoadedPath, LoadedPath.Text);
    }

    private void LayerChanged(object? sender, SelectionChangedEventArgs e)
    {
        DrawKeyboard();
        RefreshInspector();
    }
    private void PresetChanged(object? sender, SelectionChangedEventArgs e) => DrawKeyboard();

    private void WorkspaceToolbarResized(object? sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Width < 900;
        Grid.SetRow(LayerCommands, compact ? 1 : 0);
        Grid.SetColumn(LayerCommands, compact ? 0 : 1);
        Grid.SetColumnSpan(LayerCommands, compact ? 3 : 1);
    }

    private static string UserLayoutsDirectory()
    {
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolderOption.DoNotVerify), "KanataStudio", "layouts");
        string? xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        string root = Path.IsPathFullyQualified(xdg ?? "") ? xdg! :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(root, "kanata-studio", "layouts");
    }

    private async void PickPhysicalLayout(object? sender, RoutedEventArgs e)
    {
        ImportLayoutButton.IsEnabled = false;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import physical layout",
                FileTypeFilter = [LayoutJson]
            });
            using var file = files.FirstOrDefault();
            if (file == null) return;
            await using var source = await file.OpenReadAsync();
            await ImportPhysicalLayout(source, file.Name);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Status.Text = $"Could not open the physical layout. {error.Message}";
        }
        finally { ImportLayoutButton.IsEnabled = true; }
    }

    internal async Task ImportPhysicalLayout(Stream source, string fileName)
    {
        try
        {
            var (imported, snapshot) = await Task.Run(() =>
            {
                var layout = _layouts.Import(source);
                return (layout, _layouts.Load());
            });
            var installed = snapshot.Layouts.FirstOrDefault(layout =>
                string.Equals(layout.Id, imported.Id, StringComparison.OrdinalIgnoreCase))
                ?? throw new IOException("The installed layout could not be read back.");
            Preset.ItemsSource = snapshot.Layouts;
            Preset.SelectedItem = installed;
            Status.Text = $"Imported physical layout '{imported.Name}'.";
            if (snapshot.Diagnostics.Count > 0)
                Status.Text += Environment.NewLine + string.Join(Environment.NewLine, snapshot.Diagnostics);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
        {
            Status.Text = $"Could not import physical layout '{fileName}'. {error.Message}";
        }
    }

    private void SelectInferredPreset(bool keepCustom = false)
    {
        if (keepCustom && Preset.SelectedItem is PhysicalLayout current && !PhysicalLayoutCatalog.IsBuiltIn(current.Id)) return;
        var inferred = PhysicalLayout.Infer(_document.Keys);
        SelectLayout(PhysicalLayoutCatalog.GetId(inferred));
    }

    private void SelectLayout(string id) =>
        Preset.SelectedItem = Preset.Items.OfType<PhysicalLayout>().Single(layout =>
            string.Equals(layout.Id, id, StringComparison.OrdinalIgnoreCase));

    private void DrawKeyboard()
    {
        int layer = Layers.SelectedIndex;
        if (Keyboard == null) return;
        Keyboard.Children.Clear();
        Keyboard.RowDefinitions.Clear();
        if (layer < 0 || layer >= _document.LayerNames.Count || Preset.SelectedItem is not PhysicalLayout layout) return;
        int savedLayer = _saved.Keys.SequenceEqual(_document.Keys)
            ? _saved.LayerNames.ToList().IndexOf(_document.LayerNames[layer]) : -1;
        const double unit = 64;
        var rows = layout.Arrange(_document.Keys);
        bool customLayout = !PhysicalLayoutCatalog.IsBuiltIn(layout.Id);
        BoardScroll.VerticalScrollBarVisibility = string.Equals(layout.Id, PhysicalLayoutCatalog.GetId(LayoutPreset.Split),
            StringComparison.OrdinalIgnoreCase) || rows.Any(row => row.IsCustom)
            ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        bool custom = false;
        foreach (var group in rows)
        {
            if (group.IsCustom && !custom)
            {
                var label = new TextBlock { Text = "Custom keys", Foreground = Ink("Muted"),
                    FontSize = 12, Margin = new Thickness(2,10,0,3) };
                Grid.SetRow(label, Keyboard.RowDefinitions.Count);
                Keyboard.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Keyboard.Children.Add(label);
                custom = true;
            }
            int row = Keyboard.RowDefinitions.Count;
            Keyboard.RowDefinitions.Add(new RowDefinition(group.Height * unit, GridUnitType.Pixel));
            foreach (var placement in group.Keys)
            {
                if (placement.Component != PhysicalComponent.Key)
                {
                    DrawKeyboardComponent(placement, row, unit);
                    continue;
                }
                int index = placement.Index;
                bool unmapped = index < 0;
                string source = unmapped ? placement.KeyName : _document.Keys[index].Name;
                string legend = placement.Legend ?? source;
                string binding = unmapped ? "Unmapped" : _document.Binding(layer, index);
                string? badge = _document.BindingBadge(binding);
                bool modified = !unmapped && (savedLayer < 0 || binding != _saved.Binding(savedLayer, index));
                var grid = new Grid();
                bool compact = placement.Height <= 0.5 && placement.Legend != null;
                bool showLegendOnly = unmapped || ((customLayout || placement.Legend != null) && binding == source);
                bool showSource = !showLegendOnly && (placement.Height >= 1 || placement.Legend != null);
                if (showSource)
                {
                    grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    grid.RowDefinitions.Add(new RowDefinition());
                    var top = new DockPanel();
                    if (badge != null && !compact)
                    {
                        var marker = new Border { Background = Ink(badge), CornerRadius = new CornerRadius(3), Padding = new Thickness(3,0,3,0),
                            Child = new TextBlock { Text = badge, FontSize = 9, FontWeight = FontWeight.Bold, Foreground = Ink("Surface") } };
                        DockPanel.SetDock(marker, Dock.Right);
                        top.Children.Add(marker);
                    }
                    top.Children.Add(new TextBlock { Text = legend, FontSize = compact ? 10 : 11,
                        Foreground = Ink("Muted"), TextTrimming = TextTrimming.CharacterEllipsis });
                    grid.Children.Add(top);
                }
                string label = showLegendOnly ? legend : KeycapLabel(binding);
                var action = new TextBlock { Text = label, FontSize = compact && showSource ? 11 : 14, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Center,
                    Foreground = Ink(unmapped ? "Muted" : modified ? "Warning" : "Ink"), VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis };
                if (showSource) Grid.SetRow(action, 1);
                grid.Children.Add(action);
                var button = new Button
                {
                    Classes = { "keycap" }, Content = grid, Tag = index,
                    Padding = new Thickness(placement.Legend == null ? 5 : 2, compact ? 0 : 4)
                };
                if (unmapped)
                {
                    button.Opacity = 0.45;
                    button.Background = Ink("UnmappedCap");
                    button.BorderBrush = Ink("Line");
                }
                KeycapGeometry.Place(button, placement, row, unit, unit, 2);
                string bindingDescription = $"{source} → {binding}";
                string physicalDescription = placement.SecondaryLegend is { } secondary ? $"{legend} · {secondary}" : legend;
                ToolTip.SetTip(button, placement.Legend == null ? bindingDescription : $"{physicalDescription}\n{bindingDescription}");
                if (modified || index == _selectedKey) button.BorderBrush = Ink(index == _selectedKey ? "Accent" : "Warning");
                AutomationProperties.SetName(button, $"{source} → {binding}");
                button.Click += async (_, _) =>
                {
                    if (unmapped)
                    {
                        var draft = _document.AddSourceKey(source, layout);
                        int newIndex = draft.Keys.ToList().FindIndex(key => key.Name == source);
                        var dialog = new BindingDialog(draft, layer, newIndex);
                        if (await dialog.ShowDialog<bool>(this))
                        {
                            _selectedKey = newIndex;
                            ApplyBindingEdits(dialog.Document);
                            DrawKeyboard();
                            RefreshInspector();
                            RefreshState();
                        }
                        return;
                    }
                    if (_selectedKey is int previous)
                    {
                        foreach (var prior in KeyButtons(previous))
                        {
                            prior.ClearValue(Button.BorderBrushProperty);
                            if (savedLayer < 0 || _document.Binding(layer, previous) != _saved.Binding(savedLayer, previous))
                                prior.BorderBrush = Ink("Warning");
                        }
                    }
                    _selectedKey = index;
                    foreach (var matching in KeyButtons(index)) matching.BorderBrush = Ink("Accent");
                    RefreshInspector();
                };
                if (!unmapped) button.DoubleTapped += (_, _) => EditBinding(button, new RoutedEventArgs());
                Keyboard.Children.Add(button);
            }
        }
    }

    private void DrawKeyboardComponent(PlacedKey placement, int row, double unit)
    {
        Control component;
        double inset = 2;
        if (placement.Component == PhysicalComponent.TrackPoint)
        {
            component = new Avalonia.Controls.Shapes.Ellipse { Fill = Ink("Danger"), IsHitTestVisible = false, ZIndex = 1 };
            inset = 0;
        }
        else
        {
            bool fn = placement.Component == PhysicalComponent.Fn;
            string description = fn ? "Fn · firmware key" : "Fingerprint reader";
            component = new Border
            {
                Background = Ink("Surface"), BorderBrush = Ink("Line"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Child = new TextBlock { Text = fn ? "Fn" : "FP", Foreground = Ink("Muted"), FontSize = 12,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }
            };
            ToolTip.SetTip(component, description);
            AutomationProperties.SetName(component, description);
        }
        KeycapGeometry.Place(component, placement, row, unit, unit, inset);
        Keyboard.Children.Add(component);
    }

    private IEnumerable<Button> KeyButtons(int index) => Keyboard.Children.OfType<Button>().Where(button => Equals(button.Tag, index));

    private void RefreshInspector()
    {
        if (SelectedBinding == null) return;
        var layer = Layers.SelectedIndex;
        bool selected = _selectedKey.HasValue && layer >= 0 && layer < _document.LayerNames.Count;
        EditBindingButton.IsEnabled = selected;
        if (selected && _selectedKey is int index)
            SelectedBinding.Text = $"{_document.LayerNames[layer]} / {_document.Keys[index].Name}    →    {_document.Binding(layer, index)}";
        else
            SelectedBinding.Text = "Select a key to inspect its binding.";
        ToolTip.SetTip(SelectedBinding, SelectedBinding.Text);
    }

    private async void EditBinding(object? sender, RoutedEventArgs e)
    {
        if (_selectedKey is not int index || Layers.SelectedIndex < 0 || _busy) return;
        int layer = Layers.SelectedIndex;
        var dialog = new BindingDialog(_document, layer, index);
        if (await dialog.ShowDialog<bool>(this))
        {
            Status.Text = $"Assigned {_document.Keys[index].Name} on layer {_document.LayerNames[layer]}.";
            ApplyBindingEdits(dialog.Document);
            DrawKeyboard();
            RefreshInspector();
            RefreshState();
        }
        KeyButtons(index).FirstOrDefault()?.Focus();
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

    private async Task<bool> CanDiscardAsync() => !Dirty ||
        await StudioDialog.ConfirmAsync(this, "Unsaved changes", "Discard the unsaved edits to this profile?", "Discard");

    private async void WindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeAfterStop && _run == null) return;
        if (!_busy && !Dirty && _run == null) return;
        e.Cancel = true;
        if (_busy || _confirmingClose) return;
        _confirmingClose = true;
        try
        {
            if (!await CanDiscardAsync()) return;
            if (_run == null)
            {
                _closeAfterStop = true;
                Dispatcher.UIThread.Post(Close);
                return;
            }
            _run.Stop();
            _closeAfterStop = true;
            SetBusy(true);
        }
        catch (Exception ex) { ShowError("Close failed", ex.Message); }
        finally { _confirmingClose = false; }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        Toolbar.IsEnabled = !busy;
        EditorArea.IsEnabled = !busy;
        SaveButton.IsEnabled = !busy && (_path == null || Dirty);
    }

    private async void ManageLayer(object? sender, RoutedEventArgs e)
    {
        var operation = Enum.Parse<LayerOperation>((string)((Button)sender!).Tag!);
        var dialog = new AddLayerDialog(_document, Layers.SelectedIndex, operation);
        if (await dialog.ShowDialog<bool>(this) != true) return;
        _document = dialog.Document;
        Layers.ItemsSource = _document.LayerNames;
        Layers.SelectedIndex = dialog.SelectedLayer;
        DrawKeyboard();
        RefreshInspector();
        RefreshState();
        Status.Text = $"Selected layer {Layers.SelectedItem}.";
    }

    private async void EditDefinitions(object? sender, RoutedEventArgs e)
    {
        try
        {
            var group = Enum.Parse<DefinitionGroup>((string)((Button)sender!).Tag!);
            var document = await ProfileEditors.ShowEditorAsync(this, _document, group);
            if (document == null) return;
            ApplyBindingEdits(document);
            DrawKeyboard();
            RefreshInspector();
            RefreshState();
        }
        catch (FormatException ex) { ShowError("Cannot edit definitions", ex.Message); }
    }

    private async void NewProfile(object? sender, RoutedEventArgs e)
    {
        if (await CanDiscardAsync()) ShowDocument(Keymap.Create(), null);
    }

    private async void OpenProfile(object? sender, RoutedEventArgs e)
    {
        try
        {
            string? path = await StudioFiles.OpenAsync(this, "Open a Kanata profile", StudioFiles.Profile, FilePickerFileTypes.All);
            if (path == null) return;
            var opened = ProfileFiles.Open(path);
            if (!await CanDiscardAsync()) return;
            ShowDocument(opened, path);
            SetBusy(true);
            try { await SyncLoginAsync(); }
            finally { SetBusy(false); }
        }
        catch (Exception ex) { ShowError("Open failed", ex.Message); }
    }

    private void OpenSettings(object? sender, RoutedEventArgs e)
    {
        var menu = SettingsButton.ContextMenu!;
        menu.Placement = PlacementMode.Bottom;
        menu.Open(SettingsButton);
    }

    private async void ShowAbout(object? sender, RoutedEventArgs e) =>
        await new AboutDialog().ShowDialog(this);

    private async void EditProfileSettings(object? sender, RoutedEventArgs e)
    {
        var dialog = new ProfileSettingsDialog(_document, _engine, _path, _runtime);
        if (await dialog.ShowDialog<bool>(this) != true || ReferenceEquals(_document, dialog.Document)) return;
        string? selectedLayer = Layers.SelectedItem as string;
        bool sourceChanged = !_document.Keys.SequenceEqual(dialog.Document.Keys);
        _document = dialog.Document;
        if (sourceChanged)
        {
            _selectedKey = null;
            SelectInferredPreset(keepCustom: true);
        }
        Layers.ItemsSource = _document.LayerNames;
        int layerIndex = _document.LayerNames.ToList().IndexOf(selectedLayer ?? "");
        Layers.SelectedIndex = Math.Max(0, layerIndex);
        DrawKeyboard();
        RefreshInspector();
        RefreshState();
        Status.Text = "Updated profile settings.";
    }

    private async void EditSource(object? sender, RoutedEventArgs e)
    {
        var dialog = new NativeProfileDialog(_document, _engine, _path, _runtime);
        if (!await dialog.ShowDialog<bool>(this)) return;
        string? selectedLayer = Layers.SelectedItem as string;
        bool sourceChanged = !_document.Keys.SequenceEqual(dialog.Document.Keys);
        _document = dialog.Document;
        if (sourceChanged) { _selectedKey = null; SelectInferredPreset(keepCustom: true); }
        Layers.ItemsSource = _document.LayerNames;
        Layers.SelectedIndex = Math.Max(0, _document.LayerNames.ToList().IndexOf(selectedLayer ?? ""));
        DrawKeyboard();
        RefreshInspector();
        RefreshState();
        Status.Text = "Updated profile source.";
    }

    private void ApplyBindingEdits(Keymap edited)
    {
        var prepared = _runtime.PrepareBindingEdit(_document, edited);
        if (!ReferenceEquals(prepared, edited))
            Status.Text = "Enabled windows-altgr cancel-lctl-press for the AltGr remap.";
        _document = prepared;
    }

    private async void SelectEngine(object? sender, RoutedEventArgs e)
    {
        if (!await BrowseEngineAsync()) return;
        SetBusy(true);
        try { await SyncLoginAsync(useRegisteredProfile: true); }
        finally { SetBusy(false); }
    }

    private async void EditStartup(object? sender, RoutedEventArgs e)
    {
        bool windows = OperatingSystem.IsWindows();
        var dialog = new LoginDialog(_startup, _path, windows ? LoginStartup.Companion(_engine, gui: true) : _engine);
        if (await dialog.ShowDialog<bool>(this) == true)
        {
            _engine = (windows ? LoginStartup.Companion(dialog.Binary, gui: false) : dialog.Binary) ?? _engine;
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
        ToolTip.SetTip(LoginStatus, status.Detail);
    }

    private async Task<bool> BrowseEngineAsync()
    {
        try
        {
            string? path = await StudioFiles.BrowseEngineAsync(this, "Select the Kanata TTY executable");
            if (path == null) return false;
            _engine = _runtime.ResolveSelectedExecutable(path);
            RefreshState();
            return true;
        }
        catch (Exception ex) { ShowError("Cannot select Kanata", ex.Message); return false; }
    }

    private async void SaveProfile(object? sender, RoutedEventArgs e) => await WriteProfileAsync(export: false);
    private async void ExportProfile(object? sender, RoutedEventArgs e) => await WriteProfileAsync(export: true);

    private async Task WriteProfileAsync(bool export)
    {
        if (_busy || (_engine == null && !await BrowseEngineAsync())) return;
        bool chooseDestination = export || _path == null;
        string destination = _path ?? "";
        bool overwrite = false;
        if (chooseDestination)
        {
            string title = export ? "Export profile" : "Save profile";
            try
            {
                var options = new FilePickerSaveOptions
                {
                    Title = title,
                    DefaultExtension = "kbd",
                    FileTypeChoices = [StudioFiles.Profile],
                    SuggestedFileName = Path.GetFileName(_path) ?? ProfileFiles.DefaultName,
                    ShowOverwritePrompt = false
                };
                if (Path.GetDirectoryName(_path) is string folder)
                    options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(folder);
                var file = await StorageProvider.SaveFilePickerAsync(options);
                if (file?.TryGetLocalPath() is not string path) return;
                destination = path;
                overwrite = File.Exists(destination);
                if (overwrite && !await StudioDialog.ConfirmAsync(this, title, $"Replace the existing file?\n\n{destination}", "Replace")) return;
            }
            catch (Exception ex) { ShowError(title + " failed", ex.Message); return; }
        }
        SetBusy(true);
        Status.Text = "Checking the profile with Kanata…";
        try
        {
            var result = chooseDestination
                ? await ProfileFiles.ExportAsync(_document, destination, _engine!, overwrite, _runtime)
                : await ProfileFiles.SaveAsync(_document, destination, _engine!, _saved.Text, _runtime);
            if (result.ExitCode != 0)
            {
                ShowError("Validation failed", $"Kanata exited with code {result.ExitCode}.\n{result.Diagnostics}");
                return;
            }
            AppendLog($"Validated {destination} (exit 0)\n{result.Diagnostics}");
            _path = destination;
            _saved = _document;
            DrawKeyboard();
            RefreshInspector();
            RefreshState();
            Status.Text = $"{(export ? "Exported" : "Saved")} {destination}";
            await SyncLoginAsync();
        }
        catch (Exception ex) { ShowError(export ? "Export failed" : "Save failed", ex.Message); }
        finally { SetBusy(false); }
    }

    private void HandleShortcuts(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _busy) return;
        switch (e.Key, e.KeyModifiers)
        {
            case (Key.Escape, KeyModifiers.None) when OwnedWindows.Count == 0: Close(); break;
            case (Key.N, KeyModifiers.Control): NewProfile(this, e); break;
            case (Key.O, KeyModifiers.Control): OpenProfile(this, e); break;
            case (Key.S, KeyModifiers.Control) when SaveButton.IsEnabled: SaveProfile(this, e); break;
            case (Key.S, KeyModifiers.Control | KeyModifiers.Shift): ExportProfile(this, e); break;
            case (Key.F5, KeyModifiers.None) when RunButton.IsEnabled: RunClicked(this, e); break;
            case (Key.F5, KeyModifiers.Control) when RestartButton.IsEnabled: RestartClicked(this, e); break;
            case (Key.F5, KeyModifiers.Shift) when StopButton.IsEnabled: StopClicked(this, e); break;
            default: return;
        }
        e.Handled = true;
    }

    private async void RunClicked(object? sender, RoutedEventArgs e)
    {
        if (_busy || _run != null || _engine == null && !await BrowseEngineAsync()) return;
        await StartSessionAsync(null);
    }

    private async void RestartClicked(object? sender, RoutedEventArgs e)
    {
        if (!_busy && _run != null) await StartSessionAsync(_run);
    }

    private void StopClicked(object? sender, RoutedEventArgs e)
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
            session = await _runtime.StartAsync(_document, _path, _engine!, replace: previous);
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
                if (_closeAfterStop) Dispatcher.UIThread.Post(Close);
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
        var scroll = LogText.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        bool follow = scroll == null || scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - 1;
        LogText.Text = text;
        if (follow && scroll != null) Dispatcher.UIThread.Post(scroll.ScrollToEnd, DispatcherPriority.Loaded);
    }

    private void ShowError(string operation, string detail)
    {
        Status.Text = operation + ". See the process log.";
        AppendLog(operation + "\n" + detail);
        LogDrawer.IsExpanded = true;
    }
}
