using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using KanataStudio.Core;
using Xunit;

namespace KanataStudio.Screenshots;

public sealed partial class DialogFlowTests
{
    [AvaloniaTheory]
    [InlineData("Chords", "(a s) esc 40 first-release ()", "(a s) C-c 75 all-released (nav)")]
    [InlineData("Macros", "(macro a)", "(macro a b 25)")]
    [InlineData("TapDance", "(tap-dance 200 (a))", "(tap-dance-eager 210 (a b c))")]
    [InlineData("Overrides", "(fork a b (lsft))", "(fork C-c C-v (lctl))")]
    [InlineData("Aliases", "esc", "(tap-hold 175 225 esc lctl)")]
    public async Task LibraryExpressionValidatesCommitsAndCancels(string groupName, string initial, string edited)
    {
        using var host = new DialogHost();
        var group = Enum.Parse<DefinitionGroup>(groupName);
        var document = Keymap.Parse(Source);
        document = group == DefinitionGroup.Chords ? document.SetChord(null, Chord.ParseExpression(initial)) :
            document.AddAlias("example", initial);
        var library = new ProfileEditors(document, group);
        var outcome = host.Show(library);
        Preview(library, initial);
        var input = Find<TextBox>(library, "KanataExpression");
        Assert.False(input.IsReadOnly);
        SetText(input, "(");
        Invalid(library, null, "DraftError", "Missing closing parenthesis");
        if (group == DefinitionGroup.Chords) ScreenshotHelper.Capture(library, "39-expression-library-invalid.png");
        Assert.Equal(document.Text, library.Document.Text);
        SetText(input, initial);
        Assert.True(Apply(library).IsEnabled);
        SetText(input, edited);
        Assert.True(Apply(library).IsEnabled);
        ScreenshotHelper.Capture(library, $"39-expression-library-{groupName.ToLowerInvariant()}.png");
        Click(library, Apply(library));
        Assert.True(await outcome);
        Assert.Equal(edited, group == DefinitionGroup.Chords ? library.Document.ChordText(0) :
            Assert.Single(library.Document.Aliases).Action);
        Assert.Contains(Source, library.Document.Text);

        var cancelled = new ProfileEditors(document, group);
        var cancel = host.Show(cancelled);
        Preview(cancelled, initial);
        SetText(Find<TextBox>(cancelled, "KanataExpression"), edited);
        Click(cancelled, Button(cancelled, "Cancel"));
        Assert.False(await cancel);
        Assert.Equal(initial, group == DefinitionGroup.Chords ? document.ChordText(0) : Assert.Single(document.Aliases).Action);
    }

    [AvaloniaTheory]
    [InlineData("macro", "(macro a)", "(macro C-c 25 C-v)")]
    [InlineData("tap-dance", "(tap-dance 200 (a))", "(tap-dance-eager 180 (esc C-c))")]
    [InlineData("override", "(fork a b (lsft))", "(fork a b (lctl))")]
    public async Task ActionEditorAppliesTheTypedExpression(string name, string initial, string edited)
    {
        using var host = new DialogHost();
        var dialog = new ActionEditor(Keymap.Parse(Source), initial);
        var outcome = host.Show(dialog);
        Preview(dialog, initial);
        var input = Find<TextBox>(dialog, "KanataExpression");
        SetText(input, "(");
        Invalid(dialog, null, "DraftError", "Missing closing parenthesis");
        SetText(input, edited);
        Assert.Equal(edited, dialog.Result);
        ScreenshotHelper.Capture(dialog, $"40-expression-{name}.png");
        Click(dialog, Apply(dialog));
        Assert.True(await outcome);
        Assert.Equal(edited, dialog.Result);
    }

    [AvaloniaFact]
    public async Task AliasAndChordEditorsCommitTheirTypedDeclarations()
    {
        using var host = new DialogHost();
        var document = Keymap.Parse(Source);
        var alias = new AliasEditor(document, null);
        var aliasResult = host.Show(alias);
        Preview(alias, "");
        SetText(Find<TextBox>(alias, "KanataExpression"), "(defalias native (macro C-c 25 C-v))");
        Assert.True(Apply(alias).IsEnabled);
        ScreenshotHelper.Capture(alias, "41-expression-alias.png");
        Click(alias, Apply(alias));
        Assert.True(await aliasResult);
        Assert.Equal("native", alias.AliasName);
        Assert.Equal("(macro C-c 25 C-v)", Assert.Single(alias.Document.Aliases).Action);

        var chord = new ChordEditor(alias.Document, null);
        var chordResult = host.Show(chord);
        Preview(chord, "");
        SetText(Find<TextBox>(chord, "KanataExpression"), "(defchordsv2 (a s) @native 55 all-released (nav))");
        Assert.True(Apply(chord).IsEnabled);
        ScreenshotHelper.Capture(chord, "41-expression-chord.png");
        Click(chord, Apply(chord));
        Assert.True(await chordResult);
        Assert.Equal("@native", Assert.Single(chord.Document.Chords).Action);
        Assert.True(chord.Document.ConcurrentTapHold);
    }
}
