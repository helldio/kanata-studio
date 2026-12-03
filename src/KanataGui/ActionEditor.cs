using System.Windows;
using System.Windows.Controls;
using KanataGui.Core;

namespace KanataGui;

internal sealed partial class ActionEditor : EditorDialog
{
    private static readonly string[] TapModes = ["tap-hold", "tap-hold-press", "tap-hold-release", "tap-hold-release-keys"];
    private static readonly string[] LayerModes = ["layer-toggle", "layer-switch", "layer-while-held"];
    private static readonly string[] SpecialActions = ["one-shot", "caps-word", "lrld", "_", "XX"];
    private readonly string _original;

    internal ActionEditor(Keymap document, string original, string? beforeAlias = null, bool shortcutOnly = false)
        : base(shortcutOnly ? "Choose key or shortcut" : "Choose action", document, beforeAlias)
    {
        _original = original;
        var parts = NativeAction.Parts(original);
        string current = Kind(original, parts);
        string[] types = shortcutOnly ? ["Key / shortcut"] :
            ["Key / shortcut", "Layer", "Alias", "Unicode", "Special", "Tap-hold", "Tap-dance", "Macro", "Fork", "Switch"];
        if (!types.Contains(current)) types = [.. types, "Existing action"];
        var group = Guid.NewGuid().ToString();
        foreach (string type in types)
        {
            var tab = new RadioButton { Content = type, IsChecked = type == current, GroupName = group,
                Style = (Style)FindResource(ToolBar.ToggleButtonStyleKey), Padding = new Thickness(9,5,9,5) };
            Modes.Children.Add(tab);
            tab.Checked += (_, _) => Build(type, type == current ? parts : [], type == current);
        }
        Build(current, parts, true);
    }

    private static string Kind(string original, string[] p)
    {
        if (p.Length == 0)
        {
            if (original.StartsWith('@')) return "Alias";
            if (original is "lrld" or "_" or "XX") return "Special";
            return original.StartsWith('(') ? "Existing action" : "Key / shortcut";
        }
        if (p.Length == 2 && LayerModes.Contains(p[0])) return "Layer";
        if (NativeAction.ReadUnicodeText(original) != null) return "Unicode";
        if (p is ["caps-word" or "caps-word-toggle", _] ||
            p is ["caps-word-custom" or "caps-word-custom-toggle", _, var shifted, var extra] &&
            shifted.StartsWith('(') && extra.StartsWith('(') || p is ["one-shot", _, var target] &&
            (KeyCatalog.Modifiers.Any(m => m.Name == target) ||
             NativeAction.Parts(target) is ["layer-while-held" or "layer-toggle", _])) return "Special";
        if (TapModes.Contains(p[0]) && p.Length == (p[0] == TapModes[3] ? 6 : 5) &&
            (p.Length == 5 || p[5].StartsWith('('))) return "Tap-hold";
        if (p is ["tap-dance" or "tap-dance-eager", _, var taps] && taps.StartsWith('(')) return "Tap-dance";
        if (p[0] is "macro" or "macro-release-cancel") return "Macro";
        if (p is ["fork", _, _, var keys] && keys.StartsWith('(')) return "Fork";
        if (p[0] == "switch" && (p.Length - 1) % 3 == 0 &&
            Enumerable.Range(0, (p.Length - 1) / 3).All(i => p[3 + i * 3] is "break" or "fallthrough")) return "Switch";
        return "Existing action";
    }

    private void Build(string type, string[] p, bool original)
    {
        Body.Children.Clear();
        string value = original ? _original : "a";
        Func<string> generate = type switch
        {
            "Key / shortcut" => Shortcut(value),
            "Layer" => LayerAction(p),
            "Alias" => Alias(value),
            "Unicode" => Unicode(value),
            "Special" => Special(p, value),
            "Tap-hold" => TapHold(p),
            "Tap-dance" => Sequence(p, macro: false),
            "Macro" => Sequence(p, macro: true),
            "Fork" => Fork(p),
            "Switch" => Switch(p),
            _ => Existing()
        };
        string? initial = null;
        if (original)
        {
            try { initial = generate(); } catch (FormatException) { }
        }
        Generate(() =>
        {
            string result = generate();
            return initial == null ? result : NativeAction.ApplyVisualEdit(_original, initial, result);
        });
    }

    private Func<string> Existing()
    {
        Label(Body, "Keep this native action, or choose a new action type above.");
        Body.Children.Add(new TextBlock { Text = _original, TextWrapping = TextWrapping.Wrap });
        return () => _original;
    }

    private Func<string[]> Modifiers(Panel panel, IEnumerable<string> initial)
    {
        // Existing fork triggers may also include regular output keys.
        var choices = KeyCatalog.Modifiers.Select(m => (m.Name, m.Label))
            .Concat(initial.Where(k => !KeyCatalog.Modifiers.Any(m => m.Name == k)).Select(k => (k, k)));
        return Chips(panel, choices, initial, Refresh);
    }

    private Func<string> Shortcut(string action)
    {
        var (key, mods) = KeyCatalog.SplitShortcut(action);
        Label(Body, "Output key");
        var picker = new KeyPicker(Document, [key], false, Refresh);
        Body.Children.Add(picker);
        Label(Body, "Modifiers");
        var selected = Modifiers(Body, mods);
        return () => string.Concat(selected().Select(m => KeyCatalog.Modifiers.First(v => v.Name == m).Prefix)) + picker.Single;
    }

    private Func<string> LayerAction(string[] p)
    {
        var mode = Segment(Body, "Layer action", LayerModes, p.ElementAtOrDefault(0) ?? LayerModes[0]);
        Label(Body, "Target layer");
        var layer = Layer(Body, p.ElementAtOrDefault(1) ?? Document.LayerNames[0]);
        return () => NativeAction.Form(mode(), layer());
    }

    private Func<string> Alias(string value)
    {
        Label(Body, "Find alias");
        var search = new TextBox();
        var list = new ComboBox { Margin = new Thickness(0,4,0,6) };
        Body.Children.Add(search);
        Body.Children.Add(list);
        string? current = value.StartsWith('@') ? value[1..] : null;
        void Populate()
        {
            var aliases = Document.Aliases;
            var available = aliases.TakeWhile(a => a.Name != BeforeAlias).Select(a => a.Name);
            // An existing reference may resolve through a sibling include.
            if (value.StartsWith('@') && aliases.All(a => a.Name != value[1..])) available = available.Append(value[1..]);
            var names = available.Where(n => n.Contains(search.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource = names;
            if (names.Contains(current)) list.SelectedItem = current;
            else if (current == null || search.Text.Length > 0) list.SelectedItem = names.FirstOrDefault();
        }
        Populate();
        list.SelectionChanged += (_, _) => Refresh();
        search.TextChanged += (_, _) => { current = list.SelectedItem as string; Populate(); Refresh(); };
        Command(Body, "Create alias…", () =>
        {
            var dialog = new AliasEditor(Document, null, BeforeAlias) { Owner = this };
            if (dialog.ShowDialog() != true) return;
            Document = dialog.Document;
            search.Clear();
            current = dialog.AliasName;
            Populate();
            Refresh();
        });
        return () => list.SelectedItem is string name ? "@" + name : throw new FormatException("Choose or create an alias.");
    }

    private Func<string> Unicode(string value)
    {
        Label(Body, "Character or text");
        var text = new TextBox { Text = NativeAction.ReadUnicodeText(value) ?? "", Padding = new Thickness(6) };
        Body.Children.Add(text);
        text.TextChanged += (_, _) => Refresh();
        return () => NativeAction.UnicodeText(text.Text);
    }

    private Func<string> Special(string[] p, string value)
    {
        var options = new StackPanel();
        Func<string> build = () => "";
        void Select(string action)
        {
            options.Children.Clear();
            if (action is "one-shot" or "caps-word")
            {
                bool same = p.FirstOrDefault() == action ||
                    action == "caps-word" && p.FirstOrDefault()?.StartsWith("caps-word") == true;
                var time = Number(options, "Timeout (ms)", same ? p[1] : action == "one-shot" ? "500" : "2000");
                if (action == "caps-word")
                {
                    build = CapsWord(options, time, same ? p : []);
                    return;
                }
                string target = same ? p[2] : "lsft";
                var details = new StackPanel();
                Func<string> output = () => "";
                void Target(string kind)
                {
                    details.Children.Clear();
                    if (kind == "Layer")
                    {
                        var layer = Layer(details, NativeAction.Parts(target).ElementAtOrDefault(1) ?? Document.LayerNames[0]);
                        output = () => NativeAction.Form("layer-while-held", layer());
                    }
                    else
                    {
                        var mod = Segment(details, "One-shot modifier", KeyCatalog.Modifiers.Select(m => m.Label).ToArray(),
                            KeyCatalog.Modifiers.FirstOrDefault(m => m.Name == target).Label ?? "LShift");
                        output = () => KeyCatalog.Modifiers.First(m => m.Label == mod()).Name;
                    }
                }
                string kind = target.StartsWith('(') ? "Layer" : "Modifier";
                Segment(options, "One-shot target", ["Modifier", "Layer"], kind, Target);
                options.Children.Add(details);
                Target(kind);
                build = () => NativeAction.Form(action, time(), output());
            }
            else build = () => action;
        }
        var initial = p.FirstOrDefault() ?? (SpecialActions.Contains(value) ? value : "one-shot");
        if (initial.StartsWith("caps-word")) initial = "caps-word";
        Segment(Body, "Special action", SpecialActions, initial, Select, name => name switch
        {
            "lrld" => "Live reload", "_" => "Transparent", "XX" => "No action",
            "caps-word" => "Caps Word", _ => "One-shot"
        });
        Body.Children.Add(options);
        Select(initial);
        return () => build();
    }

    private Func<string> CapsWord(Panel options, Func<string> time, string[] p)
    {
        bool custom = p.Length == 4;
        var detail = new StackPanel();
        var mode = Segment(options, "Keys", ["Standard", "Custom"], custom ? "Custom" : "Standard",
            value => detail.Visibility = value == "Custom" ? Visibility.Visible : Visibility.Collapsed);
        var toggle = Segment(options, "Press again", ["Extend timeout", "End Caps Word"],
            p.FirstOrDefault()?.EndsWith("-toggle") == true ? "End Caps Word" : "Extend timeout");
        options.Children.Add(detail);
        Label(detail, "Capitalize these keys");
        var shifted = new KeyPicker(Document, custom ? NativeAction.Parts(p[2]) :
            "a b c d e f g h i j k l m n o p q r s t u v w x y z -".Split(), true, Refresh);
        detail.Children.Add(shifted);
        Label(detail, "Continue Caps Word on these keys");
        var extra = new KeyPicker(Document, custom ? NativeAction.Parts(p[3]) :
            "0 1 2 3 4 5 6 7 8 9 kp0 kp1 kp2 kp3 kp4 kp5 kp6 kp7 kp8 kp9 bspc del up down left rght".Split(), true, Refresh);
        detail.Children.Add(extra);
        detail.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        return () =>
        {
            string name = mode() == "Custom" ? "caps-word-custom" : "caps-word";
            if (toggle() == "End Caps Word") name += "-toggle";
            return mode() == "Custom" ? NativeAction.Form(name, time(), NativeAction.List(shifted.Selected),
                NativeAction.List(extra.Selected)) : NativeAction.Form(name, time());
        };
    }

    private Func<string> TapHold(string[] p)
    {
        var exceptions = new StackPanel();
        string initial = p.FirstOrDefault() ?? TapModes[0];
        void ShowKeys(string selected) => exceptions.Visibility = selected == TapModes[3] ? Visibility.Visible : Visibility.Collapsed;
        var mode = Segment(Body, "Tap-hold algorithm", TapModes, initial, ShowKeys);
        var tapTime = Number(Body, "Tap timeout (ms)", p.ElementAtOrDefault(1) ?? "200");
        var holdTime = Number(Body, "Hold timeout (ms)", p.ElementAtOrDefault(2) ?? "200");
        var tap = ActionField(Body, "Tap action", p.ElementAtOrDefault(3) ?? "esc");
        var hold = ActionField(Body, "Hold action", p.ElementAtOrDefault(4) ?? "lctl");
        Body.Children.Add(exceptions);
        Label(exceptions, "Keys that trigger an early tap");
        var keys = new KeyPicker(Document, p.Length == 6 ? NativeAction.Parts(p[5]) : [], true, Refresh, physical: true);
        exceptions.Children.Add(keys);
        ShowKeys(initial);
        return () => mode() == TapModes[3]
            ? NativeAction.Form(mode(), tapTime(), holdTime(), tap(), hold(), NativeAction.List(keys.Selected))
            : NativeAction.Form(mode(), tapTime(), holdTime(), tap(), hold());
    }

    private Func<string> Fork(string[] p)
    {
        string alternate = p.ElementAtOrDefault(2) ?? "b";
        string triggers = p.ElementAtOrDefault(3) ?? "(lsft rsft)";
        var alt = NativeAction.Parts(alternate);
        bool wrapped = alt is ["multi", var unmod, _] &&
            NativeAction.Parts(unmod) is ["unmod", var mods, "nop0"] &&
            NativeAction.Parts(mods).SequenceEqual(NativeAction.Parts(triggers)
                .Where(k => KeyCatalog.Modifiers.Any(m => m.Name == k)));
        var standard = ActionField(Body, "Base action", p.ElementAtOrDefault(1) ?? "a");
        var alternative = ActionField(Body, "Alternative action", wrapped ? alt[2] : alternate);
        Label(Body, "Trigger modifiers");
        var selected = Modifiers(Body, NativeAction.Parts(triggers));
        var behavior = Segment(Body, "While performing the alternative", ["Keep modifiers", "Suppress modifiers"],
            wrapped ? "Suppress modifiers" : "Keep modifiers");
        return () => NativeAction.Fork(standard(), alternative(), selected(), behavior() == "Suppress modifiers");
    }
}
