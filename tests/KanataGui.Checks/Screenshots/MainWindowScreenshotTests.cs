using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KanataGui.Core;
using Xunit;
using ChecksProgram = KanataGui.Checks.Program;

namespace KanataGui.Screenshots;

public sealed class MainWindowScreenshotTests
{
    [AvaloniaFact]
    public void InitialLayoutShowsKeyboardAndPalette()
    {
        using var studio = new StudioWindow();
        var window = studio.Window;
        var keyboard = Control<Grid>(window, "Keyboard");
        var board = Control<ScrollViewer>(window, "BoardScroll");
        var keys = keyboard.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.Equal(Keymap.Create().Keys.Count, keys.Length);
        Assert.All(keys, key =>
        {
            Assert.True(key.IsEffectivelyVisible && key.IsEnabled && key.Bounds.Width > 0);
            var bottomRight = key.TranslatePoint(new Point(key.Bounds.Width, key.Bounds.Height), board)!.Value;
            Assert.True(bottomRight.X <= board.Bounds.Width && bottomRight.Y <= board.Bounds.Height);
        });
        var palette = window.GetVisualDescendants().OfType<Button>()
            .Where(button => button.Tag is "Combos" or "TapDance" or "Macros" or "Overrides" or "Aliases").ToArray();
        Assert.Equal(5, palette.Length);
        double keyboardBottom = board.TranslatePoint(new Point(0, board.Bounds.Height), window)!.Value.Y;
        Assert.All(palette, button => Assert.True(button.IsEffectivelyVisible && button.IsEnabled
            && button.TranslatePoint(default, window)!.Value.Y >= keyboardBottom));
        Assert.Equal("Select a key to inspect its binding.", Control<TextBlock>(window, "SelectedBinding").Text);

        var toolbar = Control<WrapPanel>(window, "Toolbar");
        var toolbarButtons = toolbar.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.Equal(9, toolbarButtons.Length);
        Assert.All(toolbarButtons.Concat(palette), button =>
        {
            var icon = Assert.Single(button.GetVisualDescendants().OfType<PathIcon>());
            Assert.NotNull(icon.Data);
            Assert.Equal(14, icon.Width);
            Assert.Equal(14, icon.Height);
        });
        ScreenshotHelper.Capture(window, "01-main-window.png");
    }

    [AvaloniaFact]
    public void SelectingAKeyShowsTapHoldAndAliasInInspector()
    {
        const string action = "(tap-hold 175 225 esc @ctrl)";
        var document = Keymap.Create().AddAlias("ctrl", "lctl");
        int capsLock = document.Keys.Select(key => key.Name).ToList().IndexOf("caps");
        using var studio = new StudioWindow(document.Assign(0, capsLock, action));
        var window = studio.Window;
        var key = Control<Grid>(window, "Keyboard").GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Tag, capsLock));
        Assert.Contains(key.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == "TH");
        PointerClick(window, key);
        window.MouseMove(default);
        Assert.Equal($"base / caps    →    {action}", Control<TextBlock>(window, "SelectedBinding").Text);
        Assert.True(Control<Button>(window, "EditBindingButton").IsEnabled);

        ScreenshotHelper.Capture(window, "02-key-selected.png");
    }

    [AvaloniaFact]
    public void ProfileSettingsShowAltGrAndRuntimeOptions()
    {
        var document = Keymap.Create()
            .SetConfigOption("process-unmapped-keys", "yes")
            .SetConfigOption("log-layer-changes", "yes")
            .SetConfigOption("windows-altgr", Keymap.CancelLctlPress);
        using var studio = new StudioWindow(document);
        var settings = Control<Button>(studio.Window, "SettingsButton");
        PointerClick(studio.Window, settings);
        var menu = Assert.IsType<ContextMenu>(settings.ContextMenu);
        Assert.True(menu.IsOpen);
        var item = menu.Items.OfType<MenuItem>().Single(entry => Equals(entry.Header, "Profile Settings…"));
        menu.Close();
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        var dialog = Assert.Single(studio.Window.OwnedWindows.OfType<ProfileSettingsDialog>());
        try
        {
            Dispatcher.UIThread.RunJobs();
            var configured = dialog.GetVisualDescendants().OfType<CheckBox>()
                .Single(box => Equals(box.Content, "In this profile"));
            PointerClick(dialog, configured);
            var list = Assert.Single(dialog.GetVisualDescendants().OfType<ListBox>());
            var options = list.Items.OfType<ProfileSetting>().ToArray();
            Assert.Equal(new[] { "process-unmapped-keys", "log-layer-changes", "windows-altgr" }, options.Select(option => option.Key));
            list.SelectedItem = options.Single(option => option.Key == "windows-altgr");
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == "Windows  ·  windows-altgr");
            var choices = dialog.GetVisualDescendants().OfType<ComboBox>().Single(box => box.Name == "SettingChoices");
            Assert.Equal("Cancel LCtrl press", choices.SelectedItem?.ToString());

            ScreenshotHelper.Capture(dialog, "03-settings-modal.png");
        }
        finally { dialog.Close(); }
    }

    [AvaloniaFact]
    public async Task ExpandedLogDrawerShowsLiveProcessOutput()
    {
        var document = Keymap.Create();
        using var studio = new StudioWindow(document, saveProbeProfile: true);
        var window = studio.Window;
        var drawer = Control<Expander>(window, "LogDrawer");
        var log = Control<TextBox>(window, "LogText");
        var status = Control<TextBlock>(window, "RunStatus");
        var stop = Control<Button>(window, "StopButton");
        Assert.False(drawer.IsExpanded);
        PointerClick(window, Control<Button>(window, "RunButton"));
        try
        {
            await WaitUntilAsync(() => status.Text == "Running" && log.Text?.Contains("probe is running") == true);
            Assert.False(drawer.IsExpanded);
            var header = drawer.GetVisualDescendants().OfType<ToggleButton>()
                .Single(button => ReferenceEquals(button.TemplatedParent, drawer));
            PointerClick(window, header);
            Assert.True(drawer.IsExpanded);
            Assert.True(log.IsEffectivelyVisible);
            Assert.Contains("Validation passed (exit 0)", log.Text);

            ScreenshotHelper.Capture(window, "04-log-drawer.png");
        }
        finally
        {
            if (stop.IsEnabled)
            {
                stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitUntilAsync(() => status.Text != "Running");
            }
        }
    }

    [AvaloniaFact]
    public void CompactProfileShowsUnmappedThinkPadFunctionRow()
    {
        using var studio = new StudioWindow(height: 760);
        var window = studio.Window;
        Control<ComboBox>(window, "Preset").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var keys = Control<Grid>(window, "Keyboard").Children.OfType<Button>().ToArray();
        var functionKeys = keys.Where(key => Grid.GetRow(key) == 0).ToArray();
        Assert.Contains(functionKeys, key => Avalonia.Automation.AutomationProperties.GetName(key) == "esc → Unmapped");
        foreach (int n in Enumerable.Range(1, 12))
            Assert.Contains(functionKeys, key => Avalonia.Automation.AutomationProperties.GetName(key) == $"f{n} → Unmapped");
        AssertKeyboardFits(window, keys);
        ScreenshotHelper.Capture(window, "02-layout-75-thinkpad.png");
    }

    [AvaloniaFact]
    public void FullSizeLayoutFitsAndKeepsAllKeysInteractive()
    {
        var document = ChecksProgram.FullSizeProfile();
        using var studio = new StudioWindow(document, height: 760);
        var window = studio.Window;
        var preset = Control<ComboBox>(window, "Preset");
        Assert.Equal("ANSI Full-size (100%)", preset.SelectedItem?.ToString());
        Assert.Equal(new[] { "ANSI 60%", "ANSI 75% / ThinkPad", "ANSI TKL (80%)", "ANSI Full-size (100%)",
            "ABNT2 / ISO", "Split / Ortho Grid" }, preset.Items.Select(item => item?.ToString()));

        var keyboard = Control<Grid>(window, "Keyboard");
        var keys = keyboard.Children.OfType<Button>().ToArray();
        Assert.Equal(104, keys.Length);
        Assert.Equal(Enumerable.Range(0, document.Keys.Count), keys.Select(key => Assert.IsType<int>(key.Tag)).Order());
        Assert.DoesNotContain(keyboard.Children.OfType<TextBlock>(), label => label.Text == "Custom keys");
        var numpadEnter = keys.Single(key => document.Keys[(int)key.Tag!].Name == "kprt");
        var numpadPlus = keys.Single(key => document.Keys[(int)key.Tag!].Name == "kp+");
        Assert.Equal(2, Grid.GetRowSpan(numpadEnter));
        Assert.Equal(2, Grid.GetRowSpan(numpadPlus));
        AssertKeyboardFits(window, keys);
        ScreenshotHelper.Capture(window, "05-layout-fullsize.png");

        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(window.MinWidth, window.ClientSize.Width);
        Assert.Equal(window.MinHeight, window.ClientSize.Height);
        AssertKeyboardFits(window, keys);
        PointerClick(window, numpadEnter);
        Assert.Equal("base / kprt    →    kprt", Control<TextBlock>(window, "SelectedBinding").Text);
    }

    [AvaloniaFact]
    public void SourceEditorOpensFromToolbar()
    {
        using var studio = new StudioWindow();
        PointerClick(studio.Window, Control<Button>(studio.Window, "SourceButton"));
        var dialog = Assert.Single(studio.Window.OwnedWindows.OfType<NativeProfileDialog>());
        try
        {
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBox>(), box => box.Name == "NativeProfileSource");
            Assert.Contains(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == "ValidateSource");
            ScreenshotHelper.Capture(dialog, "23-source-editor.png");
        }
        finally { dialog.Close(); }
    }

    [AvaloniaFact]
    public void RemainingPhysicalLayouts()
    {
        using var studio = new StudioWindow(height: 760);
        var preset = Control<ComboBox>(studio.Window, "Preset");
        foreach (var (index, name) in new[] { (2, "06-layout-tkl.png"), (4, "07-layout-iso.png"), (5, "08-layout-split.png") })
        {
            preset.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
            studio.Window.UpdateLayout();
            Assert.NotEmpty(Control<Grid>(studio.Window, "Keyboard").Children.OfType<Button>());
            ScreenshotHelper.Capture(studio.Window, name);
        }
    }

    [AvaloniaTheory]
    [InlineData(0, "60")]
    [InlineData(1, "75")]
    [InlineData(2, "tkl")]
    [InlineData(3, "fullsize")]
    [InlineData(4, "iso")]
    [InlineData(5, "split")]
    public void PhysicalLayoutsAtMinimumWindowSize(int index, string name)
    {
        using var studio = new StudioWindow(ChecksProgram.FullSizeProfile().AddSourceKey("ro").AddSourceKey("nubs"));
        var window = studio.Window;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        Control<ComboBox>(window, "Preset").SelectedIndex = index;
        Dispatcher.UIThread.RunJobs();
        var keys = Control<Grid>(window, "Keyboard").Children.OfType<Button>().ToArray();
        Assert.Equal(Enumerable.Range(0, 106), keys.Select(key => Assert.IsType<int>(key.Tag)).Where(key => key >= 0).Order());
        ScreenshotHelper.Capture(window, $"24-minimum-layout-{name}.png");
    }

    [AvaloniaFact]
    public async Task ApplyingAnUnmappedKeyAddsItToTheSourceAndAllLayers()
    {
        var original = Keymap.Create().AddLayer("nav");
        using var studio = new StudioWindow(original);
        var window = studio.Window;
        try
        {
            Control<ComboBox>(window, "Preset").SelectedIndex = 1;
            var keyboard = Control<Grid>(window, "Keyboard");
            var functionKey = keyboard.Children.OfType<Button>().Single(key =>
                Avalonia.Automation.AutomationProperties.GetName(key) == "f1 → Unmapped");
            PointerClick(window, functionKey);
            var binding = Assert.Single(window.OwnedWindows.OfType<BindingDialog>());
            var escape = Assert.Single(binding.GetVisualDescendants().OfType<Button>(), button => Equals(button.Tag, "esc"));
            PointerClick(binding, escape);
            PointerClick(binding, Control<Button>(binding, "ApplyButton"));
            await WaitUntilAsync(() => Control<TextBlock>(window, "SelectedBinding").Text == "base / f1    →    esc");
            Assert.Equal("f1", binding.Document.Keys[^1].Name);
            Assert.Equal("esc", binding.Document.Binding(0, binding.Document.Keys.Count - 1));
            Assert.Equal("_", binding.Document.Binding(1, binding.Document.Keys.Count - 1));
            Assert.Contains(keyboard.Children.OfType<Button>(),
                key => Avalonia.Automation.AutomationProperties.GetName(key) == "f1 → esc");
            window.Close();
            var confirmation = Assert.Single(window.OwnedWindows);
            ScreenshotHelper.Capture(confirmation, "28-unsaved-confirmation.png");
            var discard = Assert.Single(confirmation.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Discard"));
            PointerClick(confirmation, discard);
            await WaitUntilAsync(() => !window.IsVisible);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            if (window.IsVisible) window.ShowDocument(original, null);
        }
    }

    [AvaloniaFact]
    public void LayerAndProfileDialogs()
    {
        using var studio = new StudioWindow();
        var document = Keymap.Create().AddLayer("navigation");
        var dialogs = new (Window Window, string File)[]
        {
            (new BindingDialog(document, 0, 0), "09-binding-dialog.png"),
            (new AddLayerDialog(document, 0, LayerOperation.Add), "10-layer-add.png"),
            (new AddLayerDialog(document, 0, LayerOperation.Duplicate), "11-layer-duplicate.png"),
            (new AddLayerDialog(document, 1, LayerOperation.Rename), "12-layer-rename.png"),
            (new AddLayerDialog(document, 1, LayerOperation.Delete), "13-layer-delete.png"),
            (new NativeProfileDialog(document), "14-native-profile.png"),
            (new LoginDialog(new LoginStartup(OperatingSystem.IsWindows() ? LoginPlatform.Windows : LoginPlatform.Linux,
                studio.DirectoryPath), null, null), "15-login-settings.png"),
            (new AliasEditor(document, null), "16-alias-editor.png"),
            (new ChordEditor(document, null), "17-combo-editor.png")
        };
        foreach (var (dialog, file) in dialogs)
        {
            try
            {
                dialog.Show(studio.Window);
                ScreenshotHelper.Capture(dialog, file);
                if (dialog is ChordEditor)
                {
                    var release = dialog.GetVisualDescendants().OfType<RadioButton>()
                        .Where(button => button.Content is "first-release" or "all-released").ToArray();
                    Assert.Equal(2, release.Length);
                    Assert.All(release, button =>
                    {
                        var viewport = button.GetVisualAncestors().OfType<ScrollContentPresenter>().First();
                        Assert.True(new Rect(viewport.Bounds.Size).Contains(LayoutAuditor.BoundsIn(button, viewport)));
                    });
                }
            }
            finally { dialog.Close(); }
        }
    }

    [AvaloniaFact]
    public void DefinitionLibrariesAndActionModes()
    {
        using var studio = new StudioWindow();
        var document = Keymap.Create().AddLayer("navigation").AddAlias("copy", "C-c")
            .AddAlias("dance", "(tap-dance 200 (a b))").AddAlias("macro", "(macro a b)")
            .AddAlias("shifted", "(fork a b (lsft))");
        foreach (var group in Enum.GetValues<DefinitionGroup>())
        {
            var dialog = new ProfileEditors(document, group);
            try
            {
                dialog.Show(studio.Window);
                ScreenshotHelper.Capture(dialog, $"18-library-{group.ToString().ToLowerInvariant()}.png");
            }
            finally { dialog.Close(); }
        }
        var editor = new ActionEditor(document, "a");
        try
        {
            editor.Show(studio.Window);
            Dispatcher.UIThread.RunJobs();
            var tabs = editor.GetVisualDescendants().OfType<RadioButton>()
                .Where(tab => tab.Content is string name && new[] { "Key / shortcut", "Layer", "Alias", "Unicode", "Special", "Tap-hold", "Tap-dance", "Macro", "Fork", "Switch" }.Contains(name)).ToArray();
            Assert.Equal(10, tabs.Length);
            foreach (var tab in tabs)
            {
                tab.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                ScreenshotHelper.Capture(editor, $"19-action-{tab.Content!.ToString()!.ToLowerInvariant().Replace(" / ", "-")}.png");
                if (Equals(tab.Content, "Key / shortcut")) AssertWholeKeyPickerRows(editor);
            }
        }
        finally { editor.Close(); }
    }

    [AvaloniaFact]
    public void NestedMacroAndSwitchEditors()
    {
        using var studio = new StudioWindow();
        var editor = new ActionEditor(Keymap.Create(), "a");
        try
        {
            editor.Show(studio.Window);
            Dispatcher.UIThread.RunJobs();
            foreach (var (mode, caption, file) in new[]
            {
                ("Macro", "Add delay…", "20-macro-delay.png"),
                ("Macro", "Add Unicode text…", "21-macro-text.png"),
                ("Switch", "Add rule…", "22-switch-rule.png")
            })
            {
                editor.GetVisualDescendants().OfType<RadioButton>().Single(tab => Equals(tab.Content, mode)).IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                editor.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, caption))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                var nested = Assert.Single(editor.OwnedWindows);
                try { ScreenshotHelper.Capture(nested, file); }
                finally { nested.Close(); }
            }
        }
        finally { editor.Close(); }
    }

    private static void AssertKeyboardFits(MainWindow window, Button[] keys)
    {
        var board = Control<ScrollViewer>(window, "BoardScroll");
        var viewport = board.GetVisualDescendants().OfType<ScrollContentPresenter>()
            .Single(presenter => ReferenceEquals(presenter.TemplatedParent, board));
        Assert.True(board.Extent.Width <= board.Viewport.Width && board.Extent.Height <= board.Viewport.Height);
        Assert.All(keys, key =>
        {
            Assert.True(key.IsEffectivelyVisible && key.IsEnabled && key.Bounds.Width > 0 && key.Bounds.Height > 0);
            var start = key.TranslatePoint(default, viewport)!.Value;
            var end = key.TranslatePoint(new Point(key.Bounds.Width, key.Bounds.Height), viewport)!.Value;
            var viewportSize = viewport.Bounds.Size;
            const double tolerance = 0.5;
            Assert.True(start.X >= -tolerance && start.Y >= -tolerance
                && end.X > start.X && end.Y > start.Y
                && end.X <= viewportSize.Width + tolerance && end.Y <= viewportSize.Height + tolerance,
                $"Key {ToolTip.GetTip(key)} exceeds the viewport at {start}–{end} in {viewportSize}.");
        });
    }

    private static void AssertWholeKeyPickerRows(Window window)
    {
        var picker = Assert.Single(window.GetVisualDescendants().OfType<KeyPicker>());
        var results = Assert.Single(picker.Children.OfType<ScrollViewer>(), scroll => scroll.Content is WrapPanel);
        var viewport = results.GetVisualDescendants().OfType<ScrollContentPresenter>().Single();
        var clip = new Rect(viewport.Bounds.Size);
        var visible = Assert.IsType<WrapPanel>(results.Content).Children.OfType<Button>()
            .Select(button => LayoutAuditor.BoundsIn(button, viewport)).Where(bounds => bounds.Intersects(clip)).ToArray();
        Assert.Equal(3, visible.Select(bounds => bounds.Y).Distinct().Count());
        Assert.All(visible, bounds => Assert.True(clip.Contains(bounds), $"Key picker row is clipped at {bounds}."));
    }

    private static T Control<T>(Window window, string name) where T : Control =>
        Assert.IsType<T>(window.FindControl<T>(name));

    private static void PointerClick(Window window, Control target)
    {
        window.UpdateLayout();
        var center = new Point(target.Bounds.Width / 2, target.Bounds.Height / 2);
        var point = target.TranslatePoint(center, window);
        Assert.NotNull(point);
        window.MouseDown(point.Value, MouseButton.Left);
        window.MouseUp(point.Value, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(25, timeout.Token);
    }

    private sealed class StudioWindow : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("Studio screenshots ");
        public MainWindow Window { get; }
        public string DirectoryPath => _directory.FullName;

        public StudioWindow(Keymap? document = null, bool saveProbeProfile = false, double height = 980)
        {
            var platform = OperatingSystem.IsWindows() ? LoginPlatform.Windows : LoginPlatform.Linux;
            var startup = new LoginStartup(platform, _directory.FullName);
            Window = new MainWindow(startup, ChecksProgram.ProbeExecutable, new ChecksProgram.ProbeKanataRuntime())
            {
                Height = height
            };
            string? source = null;
            if (saveProbeProfile && document != null)
            {
                source = Path.Combine(_directory.FullName, "screenshot profile.kbd");
                File.WriteAllText(source, document.Text);
                File.WriteAllText(Path.Combine(_directory.FullName, "expected.txt"), document.Text);
            }

            if (document != null) Window.ShowDocument(document, source);
            Window.Show();
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            Window.Close();
            _directory.Delete(recursive: true);
        }
    }
}
