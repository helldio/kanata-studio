namespace KanataGui.Core;

public sealed partial class Keymap
{
    public IReadOnlyDictionary<string, string> ConfigOptions()
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in ConfigEntries())
            options.TryAdd(key.Read(Text), value.Read(Text));
        return options;
    }

    public Keymap SetConfigOption(string name, string? value)
    {
        NativeAction.Atom(name);
        if (value != null)
        {
            value = value.Trim();
            var expressions = NativeSyntax.Read(value);
            if (expressions.Count != 1 || expressions[0].Start != 0 || expressions[0].End != value.Length)
                throw new FormatException("Enter one Kanata value.");
        }

        foreach (var (key, current) in ConfigEntries())
        {
            if (key.Read(Text) != name) continue;
            if (value != null) return Replace(current, value);

            // Keep comments and line breaks between the directive and its value.
            var spacing = Text.AsSpan(key.End, current.Start - key.End);
            return spacing.IndexOfAnyExcept(' ', '\t') < 0
                ? Parse(Text.Remove(key.Start, current.End - key.Start))
                : Parse(Text.Remove(current.Start, current.End - current.Start).Remove(key.Start, key.End - key.Start));
        }

        if (value == null) return this;
        var config = Forms("defcfg").FirstOrDefault();
        if (config == null) return AppendForm($"(defcfg {name} {value})");
        if (config.Items!.Count % 2 == 0) throw new FormatException("A defcfg option is missing its value.");
        int close = config.End - 1;
        int lineStart = Text.LastIndexOf('\n', close - 1) + 1;
        string field = $"  {name} {value}{Newline}";
        return Text.AsSpan(lineStart, close - lineStart).IndexOfAnyExcept(' ', '\t') < 0
            ? Parse(Text.Insert(lineStart, field))
            : Parse(Text.Insert(close, Newline + field));
    }

    private Expression? ConfigValue(string name) =>
        ConfigEntries().FirstOrDefault(entry => entry.Key.Read(Text) == name).Value;

    private IEnumerable<(Expression Key, Expression Value)> ConfigEntries()
    {
        foreach (var form in Forms("defcfg"))
            for (int i = 1; i + 1 < form.Items!.Count; i += 2)
                yield return (form.Items[i], form.Items[i + 1]);
    }
}
