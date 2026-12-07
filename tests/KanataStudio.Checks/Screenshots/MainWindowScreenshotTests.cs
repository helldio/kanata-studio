using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KanataStudio.Core;
using System.Reflection;
using System.Text;
using Xunit;
using ChecksProgram = KanataStudio.Checks.Program;

namespace KanataStudio.Screenshots;

public sealed class MainWindowScreenshotTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void EscapeClosesTheUnmodifiedMainWindow(bool focusControl)
    {
        using var studio = new StudioWindow();
        if (focusControl) Control<ComboBox>(studio.Window, "Layers").Focus();
        else studio.Window.FocusManager!.ClearFocus();
        studio.Window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.False(studio.Window.IsVisible);
    }

    [AvaloniaFact]
    public async Task EscapePreservesUnsavedEditsWhenTheCloseConfirmationIsCancelled()
    {
        var original = ChecksProgram.CompactProfile();
        using var studio = new StudioWindow(original);
        var window = studio.Window;
        try
        {
            var key = Control<Grid>(window, "Keyboard").Children.OfType<Button>().First(button => Equals(button.Tag, 0));
            PointerClick(window, key);
            PointerClick(window, Control<Button>(window, "EditBindingButton"));
            var binding = Assert.Single(window.OwnedWindows.OfType<BindingDialog>());
            Control<TextBox>(binding, "ActionBox").Text = "C-c";
            PointerClick(binding, Control<Button>(binding, "ApplyButton"));
            await WaitUntilAsync(() => window.OwnedWindows.Count == 0);
            Assert.Contains('*', window.Title!);

            window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            var confirmation = Assert.Single(window.OwnedWindows);
            Assert.Equal("Unsaved changes", confirmation.Title);
            confirmation.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, RawInputModifiers.None);
            await WaitUntilAsync(() => window.OwnedWindows.Count == 0);
            Assert.True(window.IsVisible);
            Assert.Contains('*', window.Title!);
            Assert.Equal("C-c", binding.Document.Binding(0, 0));
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.ShowDocument(original, null);
        }
    }

    [AvaloniaFact]
    public void InitialLayoutShowsKeyboardAndPalette()
    {
        using var studio = new StudioWindow(height: 760);
        var window = studio.Window;
        var keyboard = Control<Grid>(window, "Keyboard");
        var board = Control<ScrollViewer>(window, "BoardScroll");
        var keys = keyboard.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.Equal("ANSI 75% / ThinkPad", Control<ComboBox>(window, "Preset").SelectedItem?.ToString());
        Assert.Equal(85, keys.Length);
        Assert.All(keys, key => Assert.True(Assert.IsType<int>(key.Tag) >= 0));
        Assert.All(keys, key =>
        {
            Assert.True(key.IsEffectivelyVisible && key.IsEnabled && key.Bounds.Width > 0);
            var bottomRight = key.TranslatePoint(new Point(key.Bounds.Width, key.Bounds.Height), board)!.Value;
            Assert.True(bottomRight.X <= board.Bounds.Width && bottomRight.Y <= board.Bounds.Height);
        });
        var palette = window.GetVisualDescendants().OfType<Button>()
            .Where(button => button.Tag is "Chords" or "TapDance" or "Macros" or "Overrides" or "Aliases").ToArray();
        Assert.Equal(5, palette.Length);
        var chords = Assert.Single(palette, button => Equals(button.Tag, "Chords"));
        Assert.Contains(chords.GetVisualDescendants().OfType<TextBlock>(), label => label.Text == "Chords");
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
    public void AboutShowsBuildVersionAndCreator()
    {
        using var studio = new StudioWindow();
        var window = studio.Window;
        var settings = Control<Button>(window, "SettingsButton");
        PointerClick(window, settings);
        var menu = Assert.IsType<ContextMenu>(settings.ContextMenu);
        Assert.True(menu.IsOpen);
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), entry => Equals(entry.Header, "About Kanata Studio…"));
        menu.Close();
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        var dialog = Assert.Single(window.OwnedWindows.OfType<AboutDialog>());
        try
        {
            var labels = dialog.GetVisualDescendants().OfType<TextBlock>();
            var assemblyVersion = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!;
            Assert.Contains(labels, label => label.Text == $"Version {assemblyVersion.InformationalVersion.Split('+')[0]}");
            Assert.Contains(labels, label => label.Text == "Created by helldio");
            ScreenshotHelper.Capture(dialog, "36-about.png");
            var close = Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => Equals(button.Content, "Close"));
            PointerClick(dialog, close);
            Assert.False(dialog.IsVisible);
        }
        finally
        {
            if (dialog.IsVisible) dialog.Close();
        }
    }

    [AvaloniaFact]
    public void NewProfileRestoresAnsi75AfterOpeningACompactProfile()
    {
        using var studio = new StudioWindow(ChecksProgram.CompactProfile(), saveProbeProfile: true);
        var window = studio.Window;
        var selector = Control<ComboBox>(window, "Preset");
        Assert.Equal("ANSI 60%", selector.SelectedItem?.ToString());

        var toolbar = Control<WrapPanel>(window, "Toolbar");
        var newProfile = Assert.Single(toolbar.Children.OfType<Button>(), button => AutomationProperties.GetName(button) == "New");
        PointerClick(window, newProfile);

        Assert.StartsWith("kanata.kbd", window.Title);
        Assert.Equal("ANSI 75% / ThinkPad", selector.SelectedItem?.ToString());
        var keys = Control<Grid>(window, "Keyboard").Children.OfType<Button>().ToArray();
        Assert.Equal(85, keys.Length);
        Assert.Contains(keys, key => AutomationProperties.GetName(key) == "f12 → f12");
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        ScreenshotHelper.Capture(window, "35-minimum-new-profile.png");
        AssertKeyboardFits(window, keys);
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
        using var studio = new StudioWindow(ChecksProgram.CompactProfile(), height: 760);
        var window = studio.Window;
        Assert.Equal("ANSI 60%", Control<ComboBox>(window, "Preset").SelectedItem?.ToString());
        SelectPreset(window, "ANSI 75% / ThinkPad");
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
        Assert.Equal(new[] { "ANSI 60%", "ANSI 65%", "ANSI 75% / ThinkPad", "ANSI TKL (80%)", "ANSI Full-size (100%)",
            "ABNT2 / ISO", "ABNT2 75%", "ABNT2 Full-size (100%)", "ThinkPad ABNT", "Split / Ortho Grid" }, preset.Items.Select(item => item?.ToString()));

        var keyboard = Control<Grid>(window, "Keyboard");
        var keys = keyboard.Children.OfType<Button>().ToArray();
        Assert.Equal(104, keys.Length);
        Assert.Equal(Enumerable.Range(0, document.Keys.Count), keys.Select(key => Assert.IsType<int>(key.Tag)).Order());
        Assert.DoesNotContain(keyboard.Children.OfType<TextBlock>(), label => label.Text == "Custom keys");
        var numpadEnter = keys.Single(key => document.Keys[(int)key.Tag!].Name == "kprt");
        var numpadPlus = keys.Single(key => document.Keys[(int)key.Tag!].Name == "kp+");
        Assert.Equal(2, Grid.GetRowSpan(numpadEnter));
        Assert.Equal(2, Grid.GetRowSpan(numpadPlus));
        AssertFunctionRow(keyboard);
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
        foreach (var (preset, name) in new[]
        {
            ("ANSI TKL (80%)", "06-layout-tkl.png"), ("ABNT2 / ISO", "07-layout-iso.png"),
            ("Split / Ortho Grid", "08-layout-split.png")
        })
        {
            SelectPreset(studio.Window, preset);
            var layout = Assert.IsType<PhysicalLayout>(Control<ComboBox>(studio.Window, "Preset").SelectedItem);
            var keyboard = Control<Grid>(studio.Window, "Keyboard");
            if (preset != "Split / Ortho Grid") AssertFunctionRow(keyboard);
            foreach (var unmapped in keyboard.Children.OfType<Button>().Where(button => Equals(button.Tag, -1)))
            {
                Assert.Equal(0.45, unmapped.Opacity);
                string nameOnly = AutomationProperties.GetName(unmapped)!.Split(" → ")[0];
                string? label = layout.Keys.First(key => key.KeyCode == nameOnly).Label;
                Assert.Equal(label ?? nameOnly, Assert.Single(unmapped.GetVisualDescendants().OfType<TextBlock>()).Text);
                Assert.InRange(Assert.IsAssignableFrom<IBrush>(unmapped.Background).Opacity, 0.01, 0.99);
            }
            ScreenshotHelper.Capture(studio.Window, name);
        }
    }

    [AvaloniaTheory]
    [InlineData("ANSI 60%", "60")]
    [InlineData("ANSI 65%", "65")]
    [InlineData("ANSI 75% / ThinkPad", "75")]
    [InlineData("ANSI TKL (80%)", "tkl")]
    [InlineData("ANSI Full-size (100%)", "fullsize")]
    [InlineData("ABNT2 / ISO", "iso")]
    [InlineData("ABNT2 75%", "abnt2-75")]
    [InlineData("ABNT2 Full-size (100%)", "abnt2-fullsize")]
    [InlineData("Split / Ortho Grid", "split")]
    public void PhysicalLayoutsAtMinimumWindowSize(string preset, string name)
    {
        var layout = PhysicalLayoutCatalog.GetEmbedded(LayoutPreset.Abnt2FullSize);
        using var studio = new StudioWindow(ChecksProgram.FullSizeProfile().AddSourceKey("ro", layout).AddSourceKey("nubs", layout));
        var window = studio.Window;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        SelectPreset(window, preset);
        var keys = Control<Grid>(window, "Keyboard").Children.OfType<Button>().ToArray();
        Assert.Equal(Enumerable.Range(0, 106), keys.Select(key => Assert.IsType<int>(key.Tag)).Where(key => key >= 0).Distinct().Order());
        ScreenshotHelper.Capture(window, $"24-minimum-layout-{name}.png");
    }

    [AvaloniaFact]
    public void Ansi65ShowsAllSixtyEightKeysAtMinimumWindowSize()
    {
        var layout = PhysicalLayoutCatalog.GetEmbedded(LayoutPreset.Ansi65);
        string keys = string.Join(' ', layout.Keys.Select(key => key.KeyCode));
        using var studio = new StudioWindow(Keymap.Parse($"(defsrc {keys})(deflayer base {keys})"));
        var window = studio.Window;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        SelectPreset(window, layout.Name);
        var caps = Control<Grid>(window, "Keyboard").Children.OfType<Button>().ToArray();
        Assert.Equal(Enumerable.Range(0, 68), caps.Select(cap => Assert.IsType<int>(cap.Tag)).Order());
        AssertKeyboardFits(window, caps);
        ScreenshotHelper.Capture(window, "34-minimum-layout-ansi-65.png");
    }

    [AvaloniaTheory]
    [InlineData(LayoutPreset.Abnt2_75, "ABNT2 75%", "29-layout-abnt2-75.png")]
    [InlineData(LayoutPreset.Abnt2FullSize, "ABNT2 Full-size (100%)", "30-layout-abnt2-fullsize.png")]
    [InlineData(LayoutPreset.ThinkPadAbnt, "ThinkPad ABNT", "31-layout-thinkpad-abnt.png")]
    public void Abnt2PresetsDisplayAndHitTestTheIsoEnter(LayoutPreset preset, string label, string screenshot)
    {
        var document = ChecksProgram.Abnt2Profile(preset);
        if (preset == LayoutPreset.ThinkPadAbnt)
            document = document.Assign(0, document.Keys.ToList().FindIndex(key => key.Name == "ro"), "esc");
        using var studio = new StudioWindow(document, height: 760);
        var window = studio.Window;
        if (preset == LayoutPreset.Abnt2FullSize)
            Assert.Equal(label, Control<ComboBox>(window, "Preset").SelectedItem?.ToString());
        SelectPreset(window, label);
        var keyboard = Control<Grid>(window, "Keyboard");
        var enter = Keycaps(keyboard, "ret").Single();
        var backslash = Keycaps(keyboard, "bksl").Single();
        var backspace = Keycaps(keyboard, "bspc").Single();
        var shift = Keycaps(keyboard, "rsft").Single();
        Assert.True(enter.Clip!.FillContains(new Point(2, 2)));
        Assert.False(enter.Clip.FillContains(new Point(2, enter.Height - 2)));
        Assert.Equal(backspace.Bounds.Right, enter.Bounds.Right, 1);
        Assert.Equal(shift.Bounds.Right, enter.Bounds.Right, 1);
        Assert.Equal(60, backslash.Width);
        if (preset == LayoutPreset.ThinkPadAbnt)
        {
            var slash = Keycaps(keyboard, "ro").Single();
            Assert.Equal(new[] { "/ ? °", "esc" }, slash.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text));
        }
        ScreenshotHelper.Capture(window, screenshot);

        PointerClick(window, enter, new Point(5, 10));
        Assert.StartsWith("base / ret", Control<TextBlock>(window, "SelectedBinding").Text);
        PointerClick(window, backslash, new Point(backslash.Width - 4, backslash.Height / 2));
        Assert.StartsWith("base / bksl", Control<TextBlock>(window, "SelectedBinding").Text);
        PointerClick(window, enter, new Point(enter.Width - 10, enter.Height - 10));
        Assert.StartsWith("base / ret", Control<TextBlock>(window, "SelectedBinding").Text);
    }

    [AvaloniaFact]
    public void ThinkPadAbntAtMinimumSizeKeepsPhysicalLegendsAndSourceBindings()
    {
        var document = ChecksProgram.Abnt2Profile(LayoutPreset.ThinkPadAbnt);
        using var studio = new StudioWindow(document);
        var window = studio.Window;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        SelectPreset(window, "ThinkPad ABNT");
        var keyboard = Control<Grid>(window, "Keyboard");
        var keys = keyboard.Children.OfType<Button>().ToArray();
        Assert.Equal(Enumerable.Range(0, 83), keys.Select(key => Assert.IsType<int>(key.Tag)).Order());
        Assert.Contains(keyboard.Children.OfType<Border>(), border => AutomationProperties.GetName(border) == "Fn · firmware key");
        Assert.Contains(keyboard.Children.OfType<Border>(), border => AutomationProperties.GetName(border) == "Fingerprint reader");
        var slash = Keycaps(keyboard, "ro").Single();
        Assert.Equal(5, Grid.GetRow(slash));
        Assert.Contains(slash.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "/ ? °");
        var up = Keycaps(keyboard, "up").Single();
        var down = Keycaps(keyboard, "down").Single();
        Assert.Equal(up.Bounds.Left, down.Bounds.Left, 1);
        Assert.True(up.Bounds.Bottom < down.Bounds.Top);
        AssertKeyboardFits(window, keys);
        ScreenshotHelper.Capture(window, "32-minimum-layout-thinkpad-abnt.png");
        PointerClick(window, slash);
        Assert.StartsWith("base / ro", Control<TextBlock>(window, "SelectedBinding").Text);
        PointerClick(window, down);
        Assert.StartsWith("base / down", Control<TextBlock>(window, "SelectedBinding").Text);
    }

    [AvaloniaFact]
    public void SplitThumbCopiesSelectOneSourceBinding()
    {
        using var studio = new StudioWindow(height: 760);
        var window = studio.Window;
        SelectPreset(window, "Split / Ortho Grid");
        var keyboard = Control<Grid>(window, "Keyboard");
        var innerColumn = new[] { "6", "y", "h", "n" }.Select(name => Keycaps(keyboard, name).Single()).ToArray();
        var spaces = Keycaps(keyboard, "spc").OrderBy(button => button.Bounds.Left).ToArray();
        Assert.Equal(2, spaces.Length);
        Assert.Equal(spaces[0].Tag, spaces[1].Tag);
        Assert.All(innerColumn, button => Assert.Equal(spaces[1].Bounds.Left, button.Bounds.Left, 1));
        PointerClick(window, spaces[1]);
        Assert.Equal("base / spc    →    spc", Control<TextBlock>(window, "SelectedBinding").Text);
        Assert.All(spaces, button => Assert.Same(StudioTheme.Brush("Accent"), button.BorderBrush));
    }

    [AvaloniaFact]
    public async Task ImportSelectsTheDocumentedSplitAndKeepsEveryCapReachable()
    {
        string readme = File.ReadAllText(Path.Combine(ScreenshotHelper.FindRepositoryDirectory(), "README.md"))
            .ReplaceLineEndings("\n");
        const string marker = "\n```json\n";
        int markerAt = readme.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(markerAt >= 0);
        int start = markerAt + marker.Length;
        int end = readme.IndexOf("\n```", start, StringComparison.Ordinal);
        byte[] json = Encoding.UTF8.GetBytes(readme[start..end]);
        var layout = PhysicalLayoutSerializer.Read(json);
        string keys = string.Join(' ', layout.Keys.Select(key => key.KeyCode));
        var document = Keymap.Parse($"(defcfg process-unmapped-keys no)\n;; Keep my profile\n(defsrc {keys})\n(deflayer base {keys})\n");
        using var studio = new StudioWindow(document);
        var window = studio.Window;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;

        using var source = new MemoryStream(json);
        await window.ImportPhysicalLayout(source, "custom split.json");
        var selector = Control<ComboBox>(window, "Preset");
        var selected = Assert.IsType<PhysicalLayout>(selector.SelectedItem);
        Assert.Equal("corne-36", selected.Id);
        Assert.Contains("Imported physical layout", Control<TextBlock>(window, "Status").Text);
        var installed = Assert.Single(Directory.GetFiles(Path.Combine(studio.DirectoryPath, "layouts"), "*.json"));
        Assert.Equal(json, File.ReadAllBytes(installed));

        var keyboard = Control<Grid>(window, "Keyboard");
        var caps = keyboard.Children.OfType<Button>().ToArray();
        Assert.Equal(Enumerable.Range(0, 36), caps.Select(cap => Assert.IsType<int>(cap.Tag)).Order());
        window.UpdateLayout();
        AssertKeyboardFits(window, caps);
        Assert.True(Keycaps(keyboard, "q").Single().Bounds.Y > Keycaps(keyboard, "e").Single().Bounds.Y);
        var bounds = caps.Select(cap => LayoutAuditor.BoundsIn(cap, keyboard)).ToArray();
        for (int i = 0; i < bounds.Length; i++)
            Assert.All(bounds.Take(i), other => Assert.False(bounds[i].Intersects(other)));
        ScreenshotHelper.Capture(window, "33-minimum-layout-imported-corne.png");

        var q = Keycaps(keyboard, "q").Single();
        PointerClick(window, q);
        Assert.Equal("base / q    →    q", Control<TextBlock>(window, "SelectedBinding").Text);

        PointerClick(window, Control<Button>(window, "SourceButton"));
        var editor = Assert.Single(window.OwnedWindows.OfType<NativeProfileDialog>());
        Assert.Equal(document.Text, editor.Document.Text);
        editor.Close();

        using var invalid = new MemoryStream(Encoding.UTF8.GetBytes("""{"id":"broken","name":"Broken","keys":[]}"""));
        await window.ImportPhysicalLayout(invalid, "invalid split.json");
        Assert.Same(selected, selector.SelectedItem);
        string? status = Control<TextBlock>(window, "Status").Text;
        Assert.Contains("invalid split.json", status);
        Assert.Contains("at least one key", status);
        Assert.Single(Directory.GetFiles(Path.Combine(studio.DirectoryPath, "layouts")));
    }

    private static IEnumerable<Button> Keycaps(Grid keyboard, string name) =>
        keyboard.Children.OfType<Button>().Where(button => AutomationProperties.GetName(button)?.StartsWith(name + " → ") == true);

    private static void AssertFunctionRow(Grid keyboard)
    {
        var row = keyboard.Children.OfType<Button>().Where(button => Grid.GetRow(button) == 0).ToArray();
        Assert.Equal(16, row.Length);
        Assert.All(row, button => Assert.Equal(button.Width, button.Height));
        double unit = keyboard.RowDefinitions[0].Height.Value;
        Assert.Equal(unit, keyboard.RowDefinitions[1].Height.Value);
        Assert.Equal(2 * unit, row[1].Bounds.Left - row[0].Bounds.Left, 1);
        Assert.Equal(1.5 * unit, row[5].Bounds.Left - row[4].Bounds.Left, 1);
        Assert.Equal(1.5 * unit, row[9].Bounds.Left - row[8].Bounds.Left, 1);
    }

    private static void SelectPreset(Window window, string label)
    {
        var chooser = Control<ComboBox>(window, "Preset");
        chooser.SelectedItem = Assert.Single(chooser.Items, item => item?.ToString() == label);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    [AvaloniaFact]
    public async Task ApplyingAnUnmappedKeyAddsItToTheSourceAndAllLayers()
    {
        var original = ChecksProgram.CompactProfile().AddLayer("nav");
        using var studio = new StudioWindow(original);
        var window = studio.Window;
        try
        {
            SelectPreset(window, "ANSI 75% / ThinkPad");
            var keyboard = Control<Grid>(window, "Keyboard");
            var functionKey = keyboard.Children.OfType<Button>().Single(key =>
                Avalonia.Automation.AutomationProperties.GetName(key) == "f1 → Unmapped");
            PointerClick(window, functionKey);
            var binding = Assert.Single(window.OwnedWindows.OfType<BindingDialog>());
            var escape = Assert.Single(binding.GetVisualDescendants().OfType<Button>(), button => Equals(button.Tag, "esc"));
            PointerClick(binding, escape);
            PointerClick(binding, Control<Button>(binding, "ApplyButton"));
            await WaitUntilAsync(() => Control<TextBlock>(window, "SelectedBinding").Text == "base / f1    →    esc");
            Assert.Equal("f1", binding.Document.Keys[0].Name);
            Assert.Equal("esc", binding.Document.Binding(0, 0));
            Assert.Equal("f1", binding.Document.Binding(1, 0));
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
            (new ChordEditor(document, null), "17-chord-editor.png")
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

    private static void PointerClick(Window window, Control target, Point? position = null)
    {
        window.UpdateLayout();
        var point = target.TranslatePoint(position ?? new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window);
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
            var catalog = new PhysicalLayoutCatalog(Path.Combine(_directory.FullName, "app layouts"),
                Path.Combine(_directory.FullName, "layouts"));
            Window = new MainWindow(startup, ChecksProgram.ProbeExecutable, new ChecksProgram.ProbeKanataRuntime(), catalog)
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
