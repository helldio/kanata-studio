using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using KanataStudio.Core;
using Xunit;

namespace KanataStudio.Screenshots;

public sealed partial class DialogFlowTests
{
    [AvaloniaFact]
    public async Task MacroLibraryBuildsReleaseCancelTimeline()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source).Assign(0, 0, "(macro a)");
        var library = new ProfileEditors(document, DefinitionGroup.Macros);
        var outcome = host.Show(library);
        Preview(library, "(macro a)");
        Click(library, Button(library, "Edit…"));
        var macro = Assert.IsType<ActionEditor>(Assert.Single(library.OwnedWindows));
        Click(macro, Button(macro, "Remove"));
        Invalid(macro, null, "DraftError", "Add at least one step");
        SelectMode(macro, "macro-release-cancel");

        Click(macro, Button(macro, "Add key / shortcut…"));
        var key = Assert.Single(macro.OwnedWindows);
        ClickKey(key, "1");
        Preview(key, "1");
        Click(key, Apply(key));
        await WaitUntil(() => macro.Result == "(macro-release-cancel Digit1)");

        Click(macro, Button(macro, "Add Unicode text…"));
        var text = Assert.Single(macro.OwnedWindows);
        Invalid(text, null, "DraftError", "printable characters");
        SetText(Editable(text), "é!");
        Preview(text, "(unicode \"é\") (unicode \"!\")");
        Click(text, Apply(text));
        await WaitUntil(() => macro.Result.Contains("(unicode \"!\")"));

        Click(macro, Button(macro, "Add delay…"));
        var delay = Assert.Single(macro.OwnedWindows);
        SetText(Editable(delay), "0");
        Invalid(delay, null, "DraftError", "whole number");
        SetText(Editable(delay), "27");
        Preview(delay, "27");
        Click(delay, Apply(delay));
        await WaitUntil(() => macro.Result.EndsWith(" 27)"));
        Click(macro, Visible<Button>(macro).Last(button => Equals(button.Content, "↑")));

        const string expected = "(macro-release-cancel Digit1 27 (unicode \"é\") (unicode \"!\"))";
        Preview(macro, expected);
        Click(macro, Apply(macro));
        await WaitUntil(() => library.Document.Binding(0, 0) == expected);
        Preview(library, expected);
        Click(library, Apply(library));
        Assert.True(await outcome);
        Assert.Equal(Source.Replace("base a", "base " + expected), library.Document.Text);
    }

    [AvaloniaFact]
    public async Task TapDanceLibraryEditsAliasAndRequiresAtLeastOneTap()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source).AddAlias("dance", "(tap-dance 200 (a))");
        var library = new ProfileEditors(document, DefinitionGroup.TapDance);
        var outcome = host.Show(library);
        Click(library, Button(library, "Edit…"));
        var alias = Assert.IsType<AliasEditor>(Assert.Single(library.OwnedWindows));
        Click(alias, Button(alias, "(tap-dance 200 (a))"));
        var dance = Assert.IsType<ActionEditor>(Assert.Single(alias.OwnedWindows));
        Click(dance, Button(dance, "Remove"));
        Invalid(dance, null, "DraftError", "Add at least one step");
        SelectMode(dance, "tap-dance-eager");
        SetText(Editable(dance), "210");
        Click(dance, Button(dance, "Add tap action…"));
        var action = Assert.Single(dance.OwnedWindows);
        ClickKey(action, "s");
        Click(action, Apply(action));
        const string expected = "(tap-dance-eager 210 (s))";
        await WaitUntil(() => dance.Result == expected);
        Preview(dance, expected);
        Click(dance, Apply(dance));
        string aliasPreview = $"(defalias dance {expected})";
        await WaitUntil(() => alias.Result == aliasPreview);
        Preview(alias, aliasPreview);
        Click(alias, Apply(alias));
        await WaitUntil(() => library.Document.Aliases.Single().Action == expected);
        Click(library, Apply(library));
        Assert.True(await outcome);
        Assert.Equal(document.Text.Replace("(tap-dance 200 (a))", expected), library.Document.Text);
    }

    [AvaloniaFact]
    public async Task OverridesLibraryEditsForkThenBuildsOrderedSwitchRules()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source).Assign(0, 0, "(fork a b (lsft))");
        var library = new ProfileEditors(document, DefinitionGroup.Overrides);
        var outcome = host.Show(library);
        Click(library, Button(library, "Edit…"));
        var picker = Assert.IsType<ActionEditor>(Assert.Single(library.OwnedWindows));
        Click(picker, Button(picker, "LShift"));
        Invalid(picker, null, "DraftError", "Select at least one trigger");
        Click(picker, Button(picker, "LCtrl"));
        SelectMode(picker, "Suppress modifiers");
        const string fork = "(fork a (multi (unmod (lctl) nop0) b) (lctl))";
        Preview(picker, fork);
        Click(picker, Apply(picker));
        await WaitUntil(() => library.Document.Binding(0, 0) == fork);
        Preview(library, fork);

        Click(library, Button(library, "Edit…"));
        picker = Assert.IsType<ActionEditor>(Assert.Single(library.OwnedWindows));
        SelectMode(picker, "Switch");
        Click(picker, Button(picker, "Add rule…"));
        var rule = Assert.Single(picker.OwnedWindows);
        SelectMode(rule, "Active layer");
        SelectLayer(rule, "nav");
        SelectMode(rule, "fallthrough");
        Preview(rule, "((layer nav)) a fallthrough");
        Click(rule, Apply(rule));
        await WaitUntil(() => picker.Result.Contains("((layer nav)) a fallthrough"));

        Click(picker, Button(picker, "Add rule…"));
        rule = Assert.Single(picker.OwnedWindows);
        Assert.True(Assert.IsType<RadioButton>(Button(rule, "Held key")).IsChecked);
        ClickKey(rule, "ralt");
        Preview(rule, "(ralt) a break");
        Click(rule, Apply(rule));
        await WaitUntil(() => picker.Result.Contains("(ralt) a break"));

        Click(picker, Button(picker, "Add rule…"));
        rule = Assert.Single(picker.OwnedWindows);
        SelectMode(rule, "Key history");
        ClickKey(rule, "d");
        SetText(Editable(rule, "1"), "9");
        Invalid(rule, null, "DraftError", "whole number from 1 to 8");
        SetText(Editable(rule, "9"), "8");
        Preview(rule, "((key-history d 8)) a break");
        Click(rule, Apply(rule));
        const string expected = "(switch\r\n  ((layer nav)) a fallthrough\r\n  (ralt) a break\r\n" +
            "  ((key-history d 8)) a break\r\n  () XX break\r\n)";
        await WaitUntil(() => picker.Result == expected);
        Preview(picker, expected);
        Click(picker, Apply(picker));
        await WaitUntil(() => library.Document.Binding(0, 0) == expected);
        Click(library, Apply(library));
        Assert.True(await outcome);
        Assert.Equal(Source.Replace("base a", "base " + expected), library.Document.Text);
    }

    [AvaloniaFact]
    public async Task ActionPickerGeneratesLayerAliasSpecialAndTapHoldVariants()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source).AddAlias("copy", "C-c");
        var picker = new ActionEditor(document, "a");
        var outcome = host.Show(picker);

        SelectMode(picker, "Layer");
        SelectLayer(picker, "nav");
        foreach (string mode in new[] { "layer-toggle", "layer-switch", "layer-while-held" })
        {
            SelectMode(picker, mode);
            Preview(picker, $"({mode} nav)");
        }

        SelectMode(picker, "Alias");
        SetText(Editable(picker), "missing");
        Invalid(picker, null, "DraftError", "Choose or create an alias");
        SetText(Editable(picker), "cop");
        Preview(picker, "@copy");

        SelectMode(picker, "Special");
        Preview(picker, "(one-shot 500 lsft)");
        SelectMode(picker, "Caps Word");
        Preview(picker, "(caps-word 2000)");
        SelectMode(picker, "Custom");
        Preview(picker, "(caps-word-custom 2000 (a b c d e f g h i j k l m n o p q r s t u v w x y z -) " +
            "(0 1 2 3 4 5 6 7 8 9 kp0 kp1 kp2 kp3 kp4 kp5 kp6 kp7 kp8 kp9 bspc del up down left rght))");
        foreach (var (label, action) in new[] { ("Live reload", "lrld"), ("Transparent", "_"), ("No action", "XX") })
        {
            SelectMode(picker, label);
            Preview(picker, action);
        }

        SelectMode(picker, "Tap-hold");
        SetText(Visible<TextBox>(picker).First(box => box.Text == "200"), "175");
        foreach (string mode in new[] { "tap-hold", "tap-hold-press", "tap-hold-release" })
        {
            SelectMode(picker, mode);
            Preview(picker, $"({mode} 175 200 esc lctl)");
        }
        SelectMode(picker, "tap-hold-release-keys");
        SetText(Editable(picker, "200"), "0");
        Invalid(picker, null, "DraftError", "whole number");
        SetText(Editable(picker, "0"), "225");
        ClickKey(picker, "s");
        Preview(picker, "(tap-hold-release-keys 175 225 esc lctl (s))");
        Click(picker, Apply(picker));
        Assert.True(await outcome);
        Assert.Same(document, picker.Document);
    }

    private static void SelectLayer(Window window, string name)
    {
        var selector = Assert.Single(Visible<ComboBox>(window));
        selector.SelectedItem = Assert.Single(selector.Items.OfType<ComboBoxItem>(), item => Equals(item.Tag, name));
        Dispatcher.UIThread.RunJobs();
    }
}
