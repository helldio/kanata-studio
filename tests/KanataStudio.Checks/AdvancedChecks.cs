using System.IO;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using System.Xml.Linq;
using KanataStudio.Core;

namespace KanataStudio.Checks;

internal static partial class Program
{
    private static string[] AdvancedActions() =>
    [
        "C-S-tab", "RC-RS-RA-RM-a", "(layer-toggle nav)", "(layer-switch base)", "(layer-while-held nav)",
        "(tap-hold 200 250 esc lsft)", "(tap-hold-press 200 250 esc lsft)", "(tap-hold-release 200 250 esc lsft)",
        "(tap-hold-release-keys 200 250 esc (layer-toggle nav) (a s))",
        "(tap-dance 180 (a C-z (layer-switch nav)))", "(tap-dance-eager 180 (a b c))",
        NativeAction.UnicodeText("\""), NativeAction.UnicodeText("é 😃"),
        "(macro Digit1 C-S-tab 40 (unicode \"λ\"))", "(macro-release-cancel a 20 b)", "(macro C-(a b) 30 Digit2)",
        NativeAction.Fork("a", "(tap-dance 180 (b c))", ["lsft", "rsft"], true),
        NativeAction.Fork("a", "b", ["lsft"], false),
        NativeAction.Switch([("((layer nav))", "@copy"), ("(lsft)", "b"), ("((key-history a 2))", "c")], "XX", "\r\n"),
        "(switch (lsft) b fallthrough ((key-history a 1)) c break)",
        "(one-shot 500 ralt)", "(one-shot 500 (layer-while-held nav))", "(caps-word 2000)",
        "(caps-word-custom-toggle 1500 (a b) (0 bspc))", "lrld", "_", "XX"
    ];

    private static void ExpectFormat(Action action, string scenario)
    {
        try { action(); }
        catch (FormatException) { return; }
        throw new InvalidOperationException($"Expected rejection for {scenario}.");
    }

    private static void CheckDefinitions()
    {
        const string text = "\uFEFF;; header\r\n(defcfg concurrent-tap-hold no)\r\n(defsrc a s d)\r\n" +
            "(defalias copy C-c ;; keep alias comment\r\n other (macro a b))\r\n" +
            "(deflayer base @copy (layer-toggle nav) _)\r\n(deflayer nav (layer-switch base) _ _)\r\n" +
            "(defchordsv2\r\n  (a #| input |# s)(multi a b)40 first-release () ;; keep neighbor\r\n  (s d) @copy 60 all-released (base)\r\n)\r\n";
        var doc = Keymap.Parse(text);
        Require(doc.LayerRoles("base").SequenceEqual(["Base", "Permanent"]) && doc.LayerRoles("nav").Contains("Momentary"),
            "Layer badges missed activation modes.");
        var chord = doc.Chords[0];
        var updated = doc.SetChord(0, Chord.ParseExpression("(a s) esc 41 first-release ()"));
        string expected = text.Replace("concurrent-tap-hold no", "concurrent-tap-hold yes").Replace("(multi a b)40", "esc 41");
        Require(updated.Text == expected && updated.Chords[1].Timeout == "60", "Chord edit lost comments or joined adjacent atoms.");
        ExpectFormat(() => doc.SetChord(null, chord with { Keys = ["s", "a"] }), "duplicate chord");
        ExpectFormat(() => doc.SetChord(null, chord with { Keys = ["a"] }), "single-key chord");
        ExpectFormat(() => updated.SetChord(0, chord with { Timeout = "0" }), "zero timeout");
        ExpectFormat(() => updated.SetChord(0, chord with { DisabledLayers = ["absent"] }), "unknown layer");
        ExpectFormat(() => Chord.ParseExpression("(a s) esc 41 first-release"), "incomplete native chord");
        ExpectFormat(() => Chord.ParseExpression("(defchordsv2 (a s) esc 41 first-release () (s d) a 40 first-release ())"),
            "multiple native chords in one edit");
        Require(updated.RemoveChord(0).Chords.Single().Action == "@copy", "Deleted the wrong chord.");
        var alias = doc.AddAlias("paste", "C-v", "other").SetAlias("other", "@paste");
        Require(alias.Text.Contains(";; keep alias comment\r\n paste C-v\r\n  other @paste"), "Alias insertion changed surrounding trivia or ordering.");
        ExpectFormat(() => alias.AddAlias("copy", "c"), "duplicate alias");
        ExpectFormat(() => alias.AddAlias("a b", "c"), "invalid alias name");
        ExpectFormat(() => alias.SetAlias("absent", "c"), "missing alias");
        ExpectFormat(() => NativeAction.UnicodeText(""), "empty Unicode text");
        var timeline = MacroStep.Read(["Digit5", "200", "(unicode \"a\")", "(unicode \"é\")", "C-", "(b c)"]);
        Require(timeline.Count == 4 && timeline[0] == new MacroStep("Key", "5") &&
            timeline[2] == new MacroStep("Text", "aé") &&
            MacroStep.Serialize("macro-release-cancel", timeline.AsEnumerable().Reverse()) ==
                "(macro-release-cancel C-(b c) (unicode \"a\") (unicode \"é\") 200 Digit5)", "Macro blocks lost grouping on reorder.");
        Require(NativeAction.ReadUnicode(NativeAction.UnicodeText("\"")) == "\"" &&
            NativeAction.ReadUnicode(NativeAction.UnicodeText("😀")) == "😀", "Unicode scalar round trip failed.");
        Console.WriteLine("Advanced document edits preserved unrelated spans, comments and CRLF.");
    }

    private static async Task CheckAdvancedFiles(string engine)
    {
        string folder = Directory.CreateTempSubdirectory("Studio advanced ç ").FullName;
        try
        {
            string path = Path.Combine(folder, "advanced actions.kbd");
            File.WriteAllText(Path.Combine(folder, "sibling.kbd"), "(defalias copy C-c)");
            var doc = Keymap.Parse("(defcfg process-unmapped-keys yes)\r\n(include sibling.kbd)\r\n(defsrc a s d)\r\n(deflayer base a s d)\r\n").AddLayer("nav");
            int i = 0;
            foreach (var action in AdvancedActions()) doc = doc.AddAlias($"action{++i}", action);
            doc = doc.SetChord(null, Chord.ParseExpression("(defchordsv2 (a s) @action1 40 first-release (nav))"))
                .SetChord(null, Chord.ParseExpression("(s d) (caps-word 2000) 55 all-released ()"));
            ExpectParser(await ProfileFiles.ExportAsync(doc, path, engine, false), 0, "advanced actions and chords with relative include");
            var reopened = ProfileFiles.Open(path);
            Require(reopened.Text == doc.Text && reopened.Aliases.Select(a => a.Action).SequenceEqual(AdvancedActions()),
                "Advanced definitions changed on reopen.");
            ExpectParser(await ProfileFiles.ExportAsync(doc.RemoveChord(1).RemoveChord(0), path, engine, true), 0, "last chord removed");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static async Task CheckLogin(string engine)
    {
        string folder = Directory.CreateTempSubdirectory("Studio login % & ç ").FullName;
        try
        {
            string profile = Path.Combine(folder, "saved profile.kbd");
            string next = Path.Combine(folder, "next profile.kbd");
            File.WriteAllText(profile, Keymap.Create().Text);
            File.WriteAllText(next, Keymap.Create().Text);
            foreach (var platform in Enum.GetValues<LoginPlatform>().Where(p => p != LoginPlatform.Windows || OperatingSystem.IsWindows()))
            {
                var startup = new LoginStartup(platform, folder);
                string bin = platform == LoginPlatform.Windows ? LoginStartup.Companion(engine, gui: true) ??
                    throw new FileNotFoundException("Install the GUI companion for Windows shortcut checks.") : engine;
                Require(startup.Inspect().State == "Inactive", "Unexpected initial startup state.");
                await startup.FollowSelectionAsync(engine, profile);
                Require(!File.Exists(startup.EntryPath), "Selecting a profile enabled startup without opt-in.");
                await startup.EnableAsync(bin, profile);
                Require(startup.Inspect() is { State: "Active", Owned: true } first && first.Target == new LoginTarget(bin, profile),
                    $"Startup readback failed on {platform}: {startup.Inspect().Detail}");
                if (platform == LoginPlatform.Linux)
                {
                    string contents = File.ReadAllText(startup.EntryPath);
                    Require(contents.Contains(" --cfg \"") && contents.Contains("%%") && contents.Contains("Terminal=false"),
                        "Desktop entry lost quoting or expanded a field code.");
                }
                if (platform == LoginPlatform.MacOS)
                {
                    var plist = XElement.Load(startup.EntryPath);
                    Require(plist.Descendants("array").Elements().Select(x => x.Value).SequenceEqual([bin, "--cfg", profile]),
                        "LaunchAgent combined its argument vector.");
                }
                await startup.FollowSelectionAsync(engine, next);
                Require(startup.Inspect().Target?.Profile == next, "Startup did not follow the saved profile.");
                var before = File.ReadAllBytes(startup.EntryPath);
                File.WriteAllText(next, "(defsrc a)(deflayer base bogus-kanata-action)");
                try { await startup.EnableAsync(bin, next); throw new Exception("Installed an invalid login profile."); }
                catch (InvalidDataException ex) when (ex.Message.Contains("bogus-kanata-action")) { }
                Require(before.SequenceEqual(File.ReadAllBytes(startup.EntryPath)), "Invalid update replaced the registration.");
                File.Delete(next);
                Require(startup.Inspect().State == "Misconfigured", "Missing profile still displayed Active.");
                startup.Disable();
                startup.Disable();
                Require(!File.Exists(startup.EntryPath) && File.Exists(profile), "Disabling startup removed an unrelated file.");
                File.WriteAllText(next, Keymap.Create().Text);
            }
            Console.WriteLine("Supported login entries installed, updated, inspected and removed in a temporary folder.");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static IEnumerable<T> Children<T>(StyledElement root) where T : StyledElement =>
        root.GetLogicalDescendants().OfType<T>();

    private static void CheckPickers(Window owner)
    {
        var doc = Keymap.Create().AddLayer("nav").AddAlias("copy", "C-c");
        foreach (var action in AdvancedActions())
        {
            var picker = new ActionEditor(doc, action) { ShowActivated = false };
            Require(picker.Result == action, $"Opening the picker rewrote {action} as {picker.Result}.");
            picker.Close();
        }
        var editor = new ActionEditor(doc, "a");
        editor.Show(owner);
        editor.UpdateLayout();
        var key = Children<ToggleButton>(editor).First(b => (b.Content as string) == "tab");
        key.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var ctrl = Children<ToggleButton>(editor).Single(b => b.Tag == null && (b.Content as string) == "LCtrl");
        ctrl.IsChecked = true;
        ctrl.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(editor.Result == "C-tab", "Visual key and modifier pills did not update the preview.");
        foreach (string type in new[] { "Layer", "Alias", "Unicode", "Special", "Tap-hold", "Tap-dance", "Macro", "Fork", "Switch" })
        {
            Children<RadioButton>(editor).Single(b => b.Content as string == type).IsChecked = true;
            editor.UpdateLayout();
        }
        editor.Close();
        var tap = new ActionEditor(doc, "(tap-hold-release-keys 180 #| hold |# 220 a @copy (s d))");
        tap.Show(owner);
        tap.UpdateLayout();
        var time = Children<TextBox>(tap).Single(t => t.Text == "220");
        time.Text = "0";
        Dispatcher.UIThread.RunJobs();
        Require(tap.Result == "" && !Children<Button>(tap).Single(b => b.IsDefault).IsEnabled, "Invalid hold timeout allowed Apply.");
        time.Text = "240";
        Dispatcher.UIThread.RunJobs();
        Require(tap.Result == "(tap-hold-release-keys 180 #| hold |# 240 a @copy (s d))", "Timeout edit lost comments or actions.");
        tap.Close();
        var chord = new ChordEditor(doc, null);
        chord.Show(owner);
        chord.UpdateLayout();
        foreach (var name in new[] { "a", "s" })
            Children<ToggleButton>(chord).First(b => b.Tag as string == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(chord.Result.Replace("\r\n", "\n") == "(defchordsv2\n  (a s) esc 40 first-release ()\n)", "Chord controls and preview disagreed.");
        chord.Close();
        Console.WriteLine("Avalonia pickers hydrated native actions and generated a shortcut from key clicks.");
    }
}
