namespace KanataGui.Core;

public sealed record SourceKey(string Name, int Row, double Width);
public sealed record NativeBlock(string? Directive, ReadOnlyMemory<char> Source);

public sealed partial class Keymap
{
    private sealed record Layer(string Name, Expression[] Actions);
    private readonly Layer[] _layers;
    public string Text { get; }
    public IReadOnlyList<SourceKey> Keys { get; }
    public IReadOnlyList<string> LayerNames { get; }

    // The complete native source is authoritative. Visual models index spans in it.
    // Blocks with no directive contain the unparsed text between forms, including comments.
    public IEnumerable<NativeBlock> NativeBlocks
    {
        get
        {
            int end = 0;
            foreach (var form in _forms)
            {
                if (end < form.Start) yield return new NativeBlock(null, Text.AsMemory(end, form.Start - end));
                yield return new NativeBlock(form.Items![0].Read(Text), Text.AsMemory(form.Start, form.End - form.Start));
                end = form.End;
            }
            if (end < Text.Length) yield return new NativeBlock(null, Text.AsMemory(end));
        }
    }

    private readonly IReadOnlyList<Expression> _forms;
    private Keymap(string text, SourceKey[] keys, Layer[] layers, IReadOnlyList<Expression> forms)
    {
        _forms = forms;
        Text = text;
        Keys = Array.AsReadOnly(keys);
        _layers = layers;
        LayerNames = Array.AsReadOnly(layers.Select(layer => layer.Name).ToArray());
    }

    public static Keymap Create()
    {
        const string layout = """
              grv 1 2 3 4 5 6 7 8 9 0 - = bspc
              tab q w e r t y u i o p [ ] bksl
              caps a s d f g h j k l ; ' ret
              lsft z x c v b n m , . / rsft
              lctl lmet lalt spc ralt rmet menu rctl
            """;
        return Parse($"(defcfg process-unmapped-keys no)\n\n(defsrc\n{layout}\n)\n\n(deflayer base\n{layout}\n)\n");
    }

    public static Keymap Parse(string text)
    {
        var forms = NativeSyntax.Read(text);
        IReadOnlyList<Expression>? source = null;
        var layers = new List<Layer>();
        foreach (var form in forms)
        {
            if (form.Items is not { Count: > 0 } items)
                throw new FormatException("Expected a top-level configuration form.");
            switch (items[0].Read(text))
            {
                case "defsrc":
                    if (source != null) throw new FormatException("The visual editor requires a single defsrc.");
                    source = items.Skip(1).ToArray();
                    break;
                case "deflayer":
                    if (items.Count < 2 || items[1].Items != null)
                        throw new FormatException("A deflayer needs a layer name.");
                    layers.Add(new Layer(items[1].Read(text), items.Skip(2).ToArray()));
                    break;
            }
        }
        if (source is not { Count: > 0 } || layers.Count == 0)
            throw new FormatException("Open a profile with a nonempty defsrc and a deflayer in the main file.");
        foreach (var layer in layers)
            if (layer.Actions.Length != source.Count)
                throw new FormatException($"Layer {layer.Name} has {layer.Actions.Length} actions for {source.Count} source keys.");

        var keys = new SourceKey[source.Count];
        int row = 0;
        for (int i = 0; i < keys.Length; i++)
        {
            if (source[i].Items != null) throw new FormatException("Each visual source key must be a key name.");
            if (i > 0 && text.AsSpan(source[i - 1].End, source[i].Start - source[i - 1].End).Contains('\n')) row++;
            string name = source[i].Read(text);
            keys[i] = new SourceKey(name, row, KeyWidth(name));
        }
        return new Keymap(text, keys, layers.ToArray(), forms);
    }

    public string Binding(int layer, int key) => _layers[layer].Actions[key].Read(Text);

    internal static double KeyWidth(string name) => name switch
    {
        "spc" => 6.25, "rsft" => 2.75, "lsft" or "ret" => 2.25, "bspc" => 2,
        "caps" => 1.75, "tab" or "bksl" => 1.5,
        "lctl" or "lmet" or "lalt" or "ralt" or "rmet" or "menu" or "rctl" => 1.25,
        _ => 1
    };

    public Keymap AddSourceKey(string keyName)
    {
        if (string.IsNullOrWhiteSpace(keyName) || NativeSyntax.Read(keyName) is not [{ Items: null } atom] || atom.Read(keyName) != keyName)
            throw new ArgumentException("Expected a physical key name.", nameof(keyName));
        if (Keys.Any(key => string.Equals(key.Name, keyName, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("The source key already exists.", nameof(keyName));
        var source = _forms.Single(form => form.Items![0].Read(Text) == "defsrc");
        var inserts = new List<(int Position, string Value)> { (source.Items![^1].End, " " + keyName) };
        inserts.AddRange(_layers.Select(layer => (layer.Actions[^1].End, " _")));
        string updated = Text;
        foreach (var (position, value) in inserts.OrderByDescending(item => item.Position))
            updated = updated.Insert(position, value);
        return Parse(updated);
    }

    public Keymap AddLayer(string name)
    {
        name = NewLayerName(name);

        string newline = Text.Contains("\r\n") ? "\r\n" : "\n";
        var rows = Keys.GroupBy(key => key.Row)
            .Select(row => "  " + string.Join(" ", row.Select(_ => "_")));
        string separator = Text.EndsWith('\n') ? newline : newline + newline;
        return Parse($"{Text}{separator}(deflayer {name}{newline}{string.Join(newline, rows)}{newline}){newline}");
    }

    public Keymap Assign(int layer, int key, string action)
    {
        action = NativeAction.Single(action);
        var old = _layers[layer].Actions[key];
        return Replace(old, action);
    }

    private Keymap Replace(Expression old, string action)
    {
        if (action == old.Read(Text)) return this;
        return Parse(NativeSyntax.ReplaceKeepingComments(Text, old, action));
    }
}
