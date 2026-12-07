using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KanataStudio.Core;
using Xunit;

namespace KanataStudio.Screenshots;

public sealed partial class DialogFlowTests
{
    private const string Source = ";; original profile\r\n(defsrc a s d f)\r\n" +
        "(deflayer base a s d f)\r\n(deflayer nav _ _ _ _)\r\n";

    [AvaloniaFact]
    public async Task EscapeCancelsOnlyTheNestedActionDraft()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source);
        var binding = new BindingDialog(document, 0, 0);
        var outcome = host.Show(binding);
        Click(binding, binding.FindControl<Button>("Choose")!);
        var picker = Assert.IsType<ActionEditor>(Assert.Single(binding.OwnedWindows));
        ClickKey(picker, "d");
        picker.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, RawInputModifiers.None);
        await WaitUntil(() => binding.OwnedWindows.Count == 0);
        Assert.True(binding.IsVisible);
        Assert.Equal("a", Editable(binding).Text);
        Assert.Same(document, binding.Document);
        binding.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(await outcome);
        Assert.Same(document, binding.Document);
    }

    [AvaloniaTheory]
    [InlineData("binding", true)]
    [InlineData("binding", false)]
    [InlineData("action", true)]
    [InlineData("action", false)]
    [InlineData("alias", true)]
    [InlineData("alias", false)]
    [InlineData("chord", true)]
    [InlineData("chord", false)]
    [InlineData("library", true)]
    [InlineData("library", false)]
    [InlineData("layer", true)]
    [InlineData("layer", false)]
    [InlineData("settings", true)]
    [InlineData("settings", false)]
    [InlineData("source", true)]
    [InlineData("source", false)]
    [InlineData("login", true)]
    [InlineData("login", false)]
    [InlineData("about", true)]
    [InlineData("about", false)]
    public async Task EscapeClosesEveryDialogWithOrWithoutFocusedControl(string screen, bool focusControl)
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source);
        StudioDialog dialog = screen switch
        {
            "binding" => new BindingDialog(document, 0, 0),
            "action" => new ActionEditor(document, "a"),
            "alias" => new AliasEditor(document, null),
            "chord" => new ChordEditor(document, null),
            "library" => new ProfileEditors(document, DefinitionGroup.Chords),
            "layer" => new AddLayerDialog(document),
            "settings" => new ProfileSettingsDialog(document),
            "source" => new NativeProfileDialog(document),
            "login" => new LoginDialog(new LoginStartup(OperatingSystem.IsWindows() ? LoginPlatform.Windows : LoginPlatform.Linux,
                host.DirectoryPath), null, null),
            "about" => new AboutDialog(),
            _ => throw new ArgumentOutOfRangeException(nameof(screen))
        };
        var outcome = host.Show(dialog);
        if (focusControl)
        {
            var input = Visible<TextBox>(dialog).FirstOrDefault(box => !box.IsReadOnly && box.IsEffectivelyEnabled);
            if (input != null)
            {
                if (screen is "binding" or "alias" or "source") SetText(input, "(unfinished draft");
                input.Focus();
                Assert.True(input.IsFocused);
            }
            else Visible<Button>(dialog).First(button => button.IsEffectivelyEnabled).Focus();
        }
        else
        {
            var initialFocus = Assert.IsAssignableFrom<Visual>(dialog.FocusManager!.GetFocusedElement());
            Assert.Same(dialog, TopLevel.GetTopLevel(initialFocus));
            // Clear logical focus without clicking or tabbing into the modal.
            dialog.FocusManager!.ClearFocus();
            Assert.Null(dialog.FocusManager.GetFocusedElement());
        }
        dialog.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(await outcome);
        Assert.False(dialog.IsVisible);
        Assert.Empty(host.ActiveDialogs);
        var edited = dialog switch
        {
            BindingDialog binding => binding.Document,
            EditorDialog editor => editor.Document,
            ProfileEditors library => library.Document,
            AddLayerDialog layer => layer.Document,
            ProfileSettingsDialog settings => settings.Document,
            NativeProfileDialog source => source.Document,
            _ => document
        };
        Assert.Same(document, edited);
    }

    [AvaloniaFact]
    public async Task BindingRejectsMalformedSourceAndCommitsNestedShortcut()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source);
        var dialog = new BindingDialog(document, 1, 1);
        var outcome = host.Show(dialog);
        var expression = Assert.Single(Visible<TextBox>(dialog));
        Assert.False(expression.IsReadOnly);
        Assert.Equal("Kanata expression", Assert.Single(Visible<Expander>(dialog)).Header);
        SetText(dialog.FindControl<TextBox>("ActionBox")!, "(multi");
        Invalid(dialog, "ApplyButton", "Error", "Missing closing parenthesis");
        ScreenshotHelper.Capture(dialog, "25-binding-validation.png");
        Assert.Same(document, dialog.Document);
        SetText(dialog.FindControl<TextBox>("ActionBox")!, "s");
        Click(dialog, dialog.FindControl<Button>("Choose")!);
        var picker = Assert.IsType<ActionEditor>(Assert.Single(dialog.OwnedWindows));
        ClickKey(picker, "d");
        Click(picker, Button(picker, "LCtrl"));
        Click(picker, Button(picker, "LShift"));
        Preview(picker, "C-S-d");
        Click(picker, Apply(picker));
        await WaitUntil(() => dialog.FindControl<TextBox>("ActionBox")!.Text == "C-S-d");
        Assert.Equal("C-S-d", expression.Text);
        Click(dialog, Apply(dialog));
        Assert.True(await outcome);
        Assert.Equal(Source.Replace("nav _ _ _ _", "nav _ C-S-d _ _"), dialog.Document.Text);
    }

    [AvaloniaFact]
    public async Task BindingExpressionCommitsDirectEditsAndDiscardsCancelledDrafts()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source);
        var dialog = new BindingDialog(document, 0, 0);
        var outcome = host.Show(dialog);
        var expression = Editable(dialog);
        Click(dialog, Visible<Button>(dialog).Single(button => Equals(button.Tag, "_")));
        Assert.Equal("_", expression.Text);
        const string action = "(tap-hold 175 225\n  esc lctl)";
        SetText(expression, action);
        Assert.True(Apply(dialog).IsEnabled);
        ScreenshotHelper.Capture(dialog, "37-binding-expression.png");
        Click(dialog, Apply(dialog));
        Assert.True(await outcome);
        Assert.Equal(Source.Replace("base a s d f", $"base {action} s d f"), dialog.Document.Text);

        var cancelled = new BindingDialog(dialog.Document, 0, 0);
        var cancel = host.Show(cancelled);
        SetText(Editable(cancelled), "C-c");
        Click(cancelled, Button(cancelled, "Cancel"));
        Assert.False(await cancel);
        Assert.Same(dialog.Document, cancelled.Document);
    }

    [AvaloniaFact]
    public async Task CannotDeleteOnlyLayer()
    {
        using var host = new DialogHost();
        var document = Keymap.Create();
        var dialog = new AddLayerDialog(document, 0, LayerOperation.Delete);
        var outcome = host.Show(dialog);
        Invalid(dialog, "ApplyButton", "Error", "Keep at least one layer");
        Click(dialog, Button(dialog, "Cancel"));
        Assert.False(await outcome);
        Assert.Same(document, dialog.Document);
    }

    [AvaloniaFact]
    public async Task AliasLibraryStagesCreationAndCancellation()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source).AddAlias("existing", "esc");
        var library = new ProfileEditors(document, DefinitionGroup.Aliases);
        var outcome = host.Show(library);
        Preview(library, "esc");
        Click(library, Button(library, "Create alias…"));
        var editor = Assert.IsType<AliasEditor>(Assert.Single(library.OwnedWindows));
        Invalid(editor, null, "DraftError", "Enter one unquoted name");
        var name = Editable(editor);
        SetText(name, "existing");
        Invalid(editor, null, "DraftError", "unique alias name");
        SetText(name, "new-alias");
        Click(editor, Button(editor, "esc"));
        var picker = Assert.IsType<ActionEditor>(Assert.Single(editor.OwnedWindows));
        SelectMode(picker, "Unicode");
        Invalid(picker, null, "DraftError", "printable characters");
        SetText(Editable(picker), "é");
        Preview(picker, "(unicode \"é\")");
        Click(picker, Apply(picker));
        await WaitUntil(() => editor.Result == "(defalias new-alias (unicode \"é\"))");
        Preview(editor, "(defalias new-alias (unicode \"é\"))");
        Click(editor, Apply(editor));
        await WaitUntil(() => library.Document.Aliases.Count == 2);
        Preview(library, "(unicode \"é\")");
        Click(library, Apply(library));
        Assert.True(await outcome);
        Assert.Equal(document.Text + "\r\n(defalias new-alias (unicode \"é\"))\r\n", library.Document.Text);

        var cancelled = new ProfileEditors(library.Document, DefinitionGroup.Aliases);
        var cancel = host.Show(cancelled);
        Click(cancelled, Button(cancelled, "Create alias…"));
        var abandoned = Assert.IsType<AliasEditor>(Assert.Single(cancelled.OwnedWindows));
        SetText(Editable(abandoned), "discarded");
        Click(abandoned, Button(abandoned, "Cancel"));
        Assert.Same(library.Document, cancelled.Document);
        Click(cancelled, Button(cancelled, "Cancel"));
        Assert.False(await cancel);
    }

    [AvaloniaFact]
    public async Task ChordLibraryCreatesEditsAndDeletesChord()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source);
        var library = new ProfileEditors(document, DefinitionGroup.Chords);
        var outcome = host.Show(library);
        Assert.Equal("Chords", library.Title);
        Assert.False(Button(library, "Edit…").IsEnabled);
        Click(library, Button(library, "Create chord…"));
        var editor = Assert.IsType<ChordEditor>(Assert.Single(library.OwnedWindows));
        Assert.Equal("Create chord", editor.Title);
        Invalid(editor, null, "DraftError", "at least two different chord keys");
        ClickKey(editor, "a");
        Invalid(editor, null, "DraftError", "at least two different chord keys");
        ClickKey(editor, "s");
        SetText(Editable(editor, "40"), "0");
        Invalid(editor, null, "DraftError", "whole number");
        SetText(Editable(editor, "0"), "51");
        SelectMode(editor, "all-released");
        Click(editor, Button(editor, "nav"));
        Preview(editor, "(defchordsv2\r\n  (a s) esc 51 all-released (nav)\r\n)");
        Click(editor, Apply(editor));
        await WaitUntil(() => library.Document.Chords.Count == 1);
        Assert.True(library.Document.ConcurrentTapHold);
        Assert.Contains(Source, library.Document.Text);
        Preview(library, "(a s) esc 51 all-released (nav)");

        Click(library, Button(library, "Edit…"));
        editor = Assert.IsType<ChordEditor>(Assert.Single(library.OwnedWindows));
        Assert.Equal("Edit chord", editor.Title);
        SetText(Editable(editor, "51"), "75");
        Preview(editor, "(a s) esc 75 all-released (nav)");
        Click(editor, Apply(editor));
        await WaitUntil(() => library.Document.Chords.Single().Timeout == "75");
        Click(library, Apply(library));
        Assert.True(await outcome);
        Assert.Equal(new[] { "(a s)", "esc", "75", "all-released", "(nav)" }, library.Document.Chords.Single().Fields);

        var remove = new ProfileEditors(library.Document, DefinitionGroup.Chords);
        var removal = host.Show(remove);
        Click(remove, Button(remove, "Delete"));
        Assert.Empty(remove.Document.Chords);
        Assert.True(remove.Document.ConcurrentTapHold);
        Assert.False(Button(remove, "Edit…").IsEnabled);
        Click(remove, Apply(remove));
        Assert.True(await removal);
    }

    [AvaloniaTheory]
    [InlineData("Chords")]
    [InlineData("TapDance")]
    [InlineData("Overrides")]
    public async Task EmptyDefinitionGroupOpensCreationAndCommitsWithoutLibrary(string groupName)
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source).AddAlias("copy", "C-c");
        var group = Enum.Parse<DefinitionGroup>(groupName);
        var cancelled = host.ShowDefinitions(document, group);
        var creation = Assert.IsAssignableFrom<EditorDialog>(host.ActiveDialog);
        Click(creation, Button(creation, "Cancel"));
        Assert.Null(await cancelled);
        Assert.Same(document, creation.Document);

        var outcome = host.ShowDefinitions(document, group);
        creation = Assert.IsAssignableFrom<EditorDialog>(host.ActiveDialog);
        if (group == DefinitionGroup.Chords)
        {
            Assert.IsType<ChordEditor>(creation);
            Assert.False(Apply(creation).IsEnabled);
            ClickKey(creation, "a");
            ClickKey(creation, "s");
        }
        else
        {
            Assert.IsType<AliasEditor>(creation);
            SetText(Editable(creation), "new-action");
        }
        ScreenshotHelper.Capture(creation, $"38-direct-create-{groupName.ToLowerInvariant()}.png");
        Click(creation, Apply(creation));
        var edited = Assert.IsType<Keymap>(await outcome);
        Assert.Contains(";; original profile\r\n", edited.Text);
        Assert.Equal("C-c", edited.Aliases.Single(alias => alias.Name == "copy").Action);
        if (group == DefinitionGroup.Chords)
            Assert.Equal(new[] { "a", "s" }, Assert.Single(edited.Chords).Keys);
        else
            Assert.Equal(group == DefinitionGroup.TapDance ? "(tap-dance 200 (a b))" : "(fork a b (lsft))",
                edited.Aliases.Single(alias => alias.Name == "new-action").Action);

        var reopen = host.ShowDefinitions(edited, group);
        var library = Assert.IsType<ProfileEditors>(host.ActiveDialog);
        Assert.True(Button(library, "Edit…").IsEnabled);
        Click(library, Button(library, "Cancel"));
        Assert.Null(await reopen);
    }

    [AvaloniaTheory]
    [InlineData("TapDance", "(tap-dance 200 (a b))")]
    [InlineData("Overrides", "(fork a b (lsft))")]
    [InlineData("Macros", "a")]
    [InlineData("Aliases", "a")]
    public async Task DefinitionLibraryRetainsDirectBindingsAndOtherEmptyGroups(string groupName, string action)
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source).Assign(0, 0, action);
        var outcome = host.ShowDefinitions(document, Enum.Parse<DefinitionGroup>(groupName));
        var library = Assert.IsType<ProfileEditors>(host.ActiveDialog);
        Assert.Equal(groupName is "TapDance" or "Overrides", Button(library, "Edit…").IsEnabled);
        Click(library, Button(library, "Cancel"));
        Assert.Null(await outcome);
    }

    [AvaloniaTheory]
    [InlineData("Add", "extra")]
    [InlineData("Duplicate", "backup")]
    [InlineData("Rename", "renamed")]
    [InlineData("Delete", "")]
    public async Task LayerDialogsApplyEditsAndPreserveReferences(string operation, string name)
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source.Replace("base a", "base (layer-while-held nav)"));
        var kind = Enum.Parse<LayerOperation>(operation);
        var dialog = new AddLayerDialog(document, 1, kind);
        var outcome = host.Show(dialog);
        if (kind != LayerOperation.Delete)
        {
            var layerName = dialog.FindControl<TextBox>("LayerName")!;
            SetText(layerName, "");
            Invalid(dialog, "ApplyButton", "Error", "unquoted name");
            SetText(layerName, "base");
            Invalid(dialog, "ApplyButton", "Error", "already exists");
            SetText(layerName, name);
            if (kind == LayerOperation.Add) dialog.FindControl<ComboBox>("TemplateChoice")!.SelectedIndex = 1;
        }
        Assert.Same(document, dialog.Document);
        Click(dialog, dialog.FindControl<Button>("ApplyButton")!);
        Assert.True(await outcome);
        Assert.StartsWith(";; original profile\r\n(defsrc a s d f)\r\n", dialog.Document.Text);
        Assert.Equal(kind switch
        {
            LayerOperation.Add => new[] { "base", "nav", "extra" },
            LayerOperation.Duplicate => ["base", "nav", "backup"],
            LayerOperation.Rename => ["base", "renamed"],
            _ => ["base"]
        }, dialog.Document.LayerNames);
        Assert.Equal(kind switch
        {
            LayerOperation.Rename => "(layer-while-held renamed)",
            LayerOperation.Delete => "(layer-while-held base)",
            _ => "(layer-while-held nav)"
        }, dialog.Document.Binding(0, 0));
        if (kind is LayerOperation.Add or LayerOperation.Duplicate)
            Assert.Equal(kind == LayerOperation.Add ? "(layer-while-held nav)" : "_", dialog.Document.Binding(2, 0));
    }

    [AvaloniaFact]
    public async Task SettingsBlockInvalidValueAndStageNestedSourceUntilApply()
    {
        using var host = new DialogHost();
        var runtime = new SourceProbe(host.DirectoryPath);
        var document = Keymap.Parse(Source);
        var dialog = new ProfileSettingsDialog(document, "probe", host.ProfilePath, runtime);
        var outcome = host.Show(dialog);
        SetText(Find<TextBox>(dialog, "SearchSettings"), "sequence-timeout");
        var value = Find<TextBox>(dialog, "SettingValue");
        SetText(value, "0");
        Invalid(dialog, null, "SettingsError", "whole number from 1");
        ScreenshotHelper.Capture(dialog, "26-settings-validation.png");
        SetText(value, "250");
        Assert.True(Apply(dialog).IsEnabled);
        Click(dialog, Find<Button>(dialog, "EditProfileSource"));
        var source = Assert.IsType<NativeProfileDialog>(Assert.Single(dialog.OwnedWindows));
        var input = Find<TextBox>(source, "NativeProfileSource");
        Assert.Equal("250", Keymap.Parse(input.Text!).ConfigOptions()["sequence-timeout"]);
        SetText(input, input.Text + ";; nested source edit\r\n");
        Click(source, Find<Button>(source, "ApplySource"));
        await WaitUntil(() => !source.IsVisible);
        Assert.Same(document, dialog.Document);
        Click(dialog, Apply(dialog));
        Assert.True(await outcome);
        Assert.Equal("250", dialog.Document.ConfigOptions()["sequence-timeout"]);
        Assert.Contains(Source, dialog.Document.Text);
        Assert.EndsWith(";; nested source edit\r\n", dialog.Document.Text);
        Assert.Single(runtime.Checked);
    }

    [AvaloniaFact]
    public async Task SourceChecksDraftShowsDiagnosticsAndCommitsOnlyAcceptedText()
    {
        using var host = new DialogHost();
        var runtime = new SourceProbe(host.DirectoryPath);
        var document = Keymap.Parse(Source);
        var dialog = new NativeProfileDialog(document, "probe", host.ProfilePath, runtime);
        var outcome = host.Show(dialog);
        var input = Find<TextBox>(dialog, "NativeProfileSource");
        var validate = Find<Button>(dialog, "ValidateSource");
        var apply = Find<Button>(dialog, "ApplySource");
        SetText(input, "(defsrc");
        Invalid(dialog, "ApplySource", "SourceDiagnostics", "Missing closing parenthesis");
        string rejected = Source.Replace("base a", "base invalid-probe-action");
        SetText(input, rejected);
        Click(dialog, validate);
        await WaitUntil(() => validate.IsEnabled && runtime.Checked.Count == 1);
        Invalid(dialog, "ApplySource", "SourceDiagnostics", "Kanata exit 1");
        ScreenshotHelper.Capture(dialog, "27-source-validation.png");
        Assert.Same(document, dialog.Document);
        string valid = Source.Replace("base a", "base C-z");
        SetText(input, valid);
        Click(dialog, validate);
        await WaitUntil(() => validate.IsEnabled && runtime.Checked.Count == 2);
        Assert.Contains("Kanata exit 0", Find<TextBlock>(dialog, "SourceDiagnostics").Text);
        Click(dialog, apply);
        Assert.True(await outcome.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(valid, dialog.Document.Text);
        Assert.Equal(new[] { rejected, valid, valid }, runtime.Checked);
        Assert.Empty(Directory.GetFiles(host.DirectoryPath));
    }

    private sealed class SourceProbe(string directory) : IKanataRuntimeService
    {
        public List<string> Checked { get; } = [];
        public string? FindExecutable() => "probe";
        public string ResolveSelectedExecutable(string path) => path;
        public Keymap PrepareBindingEdit(Keymap current, Keymap edited) => edited;
        public Task<KanataRun> StartAsync(Keymap document, string? path, string executable, KanataRun? replace = null) =>
            throw new InvalidOperationException("Source validation must never launch a remapper.");

        public async Task<ParserResult> CheckAsync(string executable, string path)
        {
            Assert.Equal("probe", executable);
            Assert.Equal(directory, Path.GetDirectoryName(path));
            string text = await File.ReadAllTextAsync(path);
            Checked.Add(text);
            return text.Contains("invalid-probe-action", StringComparison.Ordinal)
                ? new(1, "Unknown key/action: invalid-probe-action") : new(0, "config file is valid");
        }
    }

    private static IEnumerable<T> Visible<T>(Window window) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Where(control => control.IsEffectivelyVisible);

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(Visible<T>(window), control => control.Name == name);

    private static Button Button(Window window, string caption) =>
        Assert.Single(Visible<Button>(window), button => button.Tag == null && Equals(button.Content, caption));

    private static Button Apply(Window window) => Button(window, "_Apply");

    private static TextBox Editable(Window window, string? value = null) =>
        Assert.Single(Visible<TextBox>(window), box => !box.IsReadOnly && box.Name != "KanataExpression" && (value == null || box.Text == value));

    private static void SetText(TextBox input, string text)
    {
        input.Text = text;
        Dispatcher.UIThread.RunJobs();
    }

    private static void SelectMode(Window window, string caption)
    {
        var radio = Assert.IsType<RadioButton>(Button(window, caption));
        Click(window, radio);
        Assert.True(radio.IsChecked);
    }

    private static void ClickKey(Window window, string name) =>
        Click(window, Visible<ToggleButton>(window).First(button => Equals(button.Tag, name)));

    private static void Click(Window window, Control target)
    {
        Assert.True(target.IsEffectivelyEnabled);
        target.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window);
        Assert.NotNull(point);
        window.MouseDown(point.Value, MouseButton.Left);
        window.MouseUp(point.Value, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Preview(Window window, string expected)
    {
        var preview = Assert.Single(Visible<Expander>(window), control => Equals(control.Header, "Kanata expression"));
        preview.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(expected, Assert.IsType<TextBox>(preview.Content).Text);
        LayoutAuditor.AssertFits(window, window.Title ?? "expanded preview");
    }

    private static void Invalid(Window window, string? applyName, string errorName, string message)
    {
        Assert.False((applyName == null ? Apply(window) : Find<Button>(window, applyName)).IsEffectivelyEnabled);
        Assert.Contains(message, Find<TextBlock>(window, errorName).Text);
        LayoutAuditor.AssertFits(window, window.Title ?? "invalid dialog");
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(20, timeout.Token);
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class DialogHost : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("Kanata dialog é ");
        private readonly Window _owner = new();
        public string DirectoryPath => _folder.FullName;
        public string ProfilePath => Path.Combine(DirectoryPath, "test profile.kbd");

        public DialogHost() => _owner.Show();

        public Window ActiveDialog => Assert.Single(_owner.OwnedWindows);
        public IReadOnlyList<Window> ActiveDialogs => _owner.OwnedWindows;

        public Task<Keymap?> ShowDefinitions(Keymap document, DefinitionGroup group)
        {
            var result = ProfileEditors.ShowEditorAsync(_owner, document, group);
            Dispatcher.UIThread.RunJobs();
            ActiveDialog.UpdateLayout();
            return result.WaitAsync(TimeSpan.FromSeconds(10));
        }

        public Task<bool> Show(Window dialog)
        {
            var result = dialog.ShowDialog<bool>(_owner);
            Dispatcher.UIThread.RunJobs();
            dialog.UpdateLayout();
            return result.WaitAsync(TimeSpan.FromSeconds(10));
        }

        public void Dispose()
        {
            _owner.Close();
            _folder.Delete(recursive: true);
        }
    }
}
