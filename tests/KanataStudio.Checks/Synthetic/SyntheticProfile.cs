using System.Globalization;
using KanataStudio.Core;

namespace KanataStudio.Synthetic;

internal sealed class SyntheticProfile
{
    public const string IncludedFile = "synthetic-actions.kbd";
    public const string IncludedText = "(defalias included C-S-c)\n";
    public const string Overrides = "(defoverrides (1) (lsft 1) (lsft 1) (1))";
    public const string Ending = ";; Preserve this footer é 中";

    private readonly string _newline;
    private readonly int _seed;
    public string[][] Rows { get; }
    public string[] Layers { get; }
    public string[][] Actions { get; }
    public AliasBinding Alias { get; }
    public Chord[] Chords { get; }
    public Dictionary<string, string> Settings { get; }

    public SyntheticProfile(LayoutPreset preset, int seed)
    {
        _seed = seed;
        int variant = seed % 20;
        var random = new Random(seed);
        _newline = variant % 2 == 0 ? "\n" : "\r\n";
        var projected = PhysicalLayout.Arrange(preset == LayoutPreset.Ansi60 ? [new SourceKey("grv", 0, 1)] : [], preset);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var physicalRows = projected.Select(row => row.Keys.Where(key => key.Component == PhysicalComponent.Key)
            .Select(key => key.KeyName).Where(seen.Add).ToArray()).ToArray();
        Rows = preset == LayoutPreset.Split
            ? physicalRows.SelectMany(row => row).Chunk(8 + variant % 5).ToArray()
            : physicalRows;
        string[] keys = Rows.SelectMany(row => row).ToArray();
        Layers = variant % 3 == 0 ? ["base", $"nav-{seed}", $"symbols-{seed}", "extra"] :
            ["base", $"nav-{seed}", $"symbols-{seed}"];
        string nav = Layers[1], symbols = Layers[2];
        Alias = new("synthetic", "A-S-z");
        string Timeout() => random.Next(40, 750).ToString(CultureInfo.InvariantCulture);
        Settings = new()
        {
            ["process-unmapped-keys"] = variant % 2 == 0 ? "yes" : "no",
            ["log-layer-changes"] = variant % 3 == 0 ? "yes" : "no",
            ["sequence-timeout"] = Timeout()
        };
        string output = new[] { "a", "z", "1", "f12" }[variant % 4];
        string unicode = new[] { "é", "漢", "🙂", "\";(" }[(variant / 2) % 4];
        string[] actions =
        [
            "C-S-tab", "@included", "@synthetic", NativeAction.UnicodeText(unicode),
            NativeAction.Form("layer-toggle", nav), NativeAction.Form("layer-switch", symbols),
            NativeAction.Form("layer-while-held", nav),
            NativeAction.Form("one-shot", Timeout(), variant % 2 == 0 ? "lsft" : $"(layer-while-held {nav})"),
            NativeAction.Form("caps-word", Timeout()), "(caps-word-custom-toggle 120 (a b) (bspc))", "lrld", "_", "XX",
            NativeAction.Form("tap-hold", Timeout(), Timeout(), output, "lctl"),
            NativeAction.Form("tap-hold-press", Timeout(), Timeout(), "esc", $"(layer-while-held {nav})"),
            NativeAction.Form("tap-hold-release", Timeout(), Timeout(), "@synthetic", "lalt"),
            NativeAction.Form("tap-hold-release-keys", Timeout(), Timeout(), "tab", "lsft", "(a s)"),
            NativeAction.Form("tap-dance", Timeout(), "(a @synthetic)"),
            NativeAction.Form("tap-dance-eager", Timeout(), "(b c d)"),
            MacroStep.Serialize("macro", [new("Key", "C-b"), new("Delay", Timeout()), new("Key", "1"), new("Text", unicode)]),
            MacroStep.Serialize("macro-release-cancel", [new("Key", "f2"), new("Text", "ç!"), new("Delay", Timeout())]),
            NativeAction.Fork("a", "b", ["lsft", "rsft"], false),
            NativeAction.Fork("c", "d", ["lctl", "ralt"], true),
            NativeAction.Switch([
                ($"((layer {nav}))", "home", "fallthrough"),
                ("(lsft)", "end", "break"),
                ($"((key-history {output} {variant % 8 + 1}))", "@synthetic", "fallthrough"),
                ("()", "XX", "break")
            ], _newline)
        ];
        Chords =
        [
            new(["a", "s"], "esc", Timeout(), "first-release", []),
            new(["j", "k", "l"], "@synthetic", Timeout(), "all-released", [nav])
        ];
        var slots = Enumerable.Range(0, Layers.Length * keys.Length).Where(slot => slot != 0).ToArray();
        random.Shuffle(slots);
        Actions = Layers.Select((_, layer) => layer == 0 ? keys.ToArray() :
            Enumerable.Repeat("_", keys.Length).ToArray()).ToArray();
        for (int i = 0; i < actions.Length; i++)
            Actions[slots[i] / keys.Length][slots[i] % keys.Length] = actions[i];
    }

    // Keep expected key and action tables independent of the editor's serialization.
    public Keymap Generate()
    {
        string indent = _seed % 2 == 0 ? "  " : "\t";
        string gap = _seed % 3 == 0 ? "  " : " ";
        string[] source = Rows.Select((row, index) =>
            indent + string.Join(gap, row) + $" ;; source row {index}").ToArray();
        string[] keys = Rows.SelectMany(row => row).ToArray();
        string[] lines =
        [
            (_seed % 5 == 0 ? "\uFEFF" : "") + $";; Synthetic profile {_seed} é", $"(include {IncludedFile})",
            Overrides, "", "(defsrc", .. source, ")", "",
            "(deflayer base", indent + string.Join(gap, keys) + " ;; base bindings", ")", Ending, ""
        ];
        var document = Keymap.Parse(string.Join(_newline, lines));
        foreach (var (key, value) in Settings)
            document = document.SetConfigOption(key, value);
        document = document.AddAlias(Alias.Name, Alias.Action);
        foreach (string layer in Layers.Skip(1))
            document = document.AddLayer(layer);
        for (int layer = 0; layer < Actions.Length; layer++)
            for (int key = 0; key < Actions[layer].Length; key++)
                if (Actions[layer][key] != document.Binding(layer, key))
                    document = document.Assign(layer, key, Actions[layer][key]);
        foreach (var chord in Chords)
            document = document.SetChord(null, chord);
        return document;
    }
}
