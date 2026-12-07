namespace KanataStudio.Core;

public sealed partial class Keymap
{
    private string NewLayerName(string value)
    {
        string name = NativeAction.Atom(value.Trim());
        if (name.Any(char.IsWhiteSpace)) throw new FormatException("Enter a layer name without whitespace.");
        foreach (var form in Forms("deflayer").Concat(Forms("deflayermap")))
        {
            if (form.Items is not { Count: >= 2 } fields) continue;
            var declared = fields[1].Items?.FirstOrDefault() ?? fields[1];
            if (declared.Read(Text) == name) throw new FormatException($"A layer named {name} already exists.");
        }
        return name;
    }

    public Keymap DuplicateLayer(int index, string name)
    {
        name = NewLayerName(name);
        var form = Forms("deflayer").ElementAt(index);
        var token = form.Items![1];
        string copy = form.Read(Text).Remove(token.Start - form.Start, token.End - token.Start)
            .Insert(token.Start - form.Start, name);
        return AppendForm(copy);
    }

    private sealed record Reference(Expression Token, string[]? DisabledLayers = null);

    private IEnumerable<Reference> References(string name, Expression? excluding = null)
    {
        var variables = new Dictionary<string, string>();
        foreach (var form in Forms("defvar"))
        {
            var fields = form.Items!;
            for (int i = 1; i + 1 < fields.Count; i += 2)
                if (fields[i + 1].Items == null)
                    variables["$" + fields[i].Read(Text)] = fields[i + 1].Read(Text);
        }
        string Target(Expression token)
        {
            string value = token.Read(Text);
            for (int i = 0; i < variables.Count && variables.TryGetValue(value, out var resolved); i++)
                value = resolved;
            return value;
        }
        IEnumerable<Reference> Visit(Expression node)
        {
            if (node.Items is not { Count: > 0 } items) yield break;
            if (items.Count == 2 && items[0].Read(Text) is
                "layer-toggle" or "layer-switch" or "layer-while-held" or "layer" or "base-layer" &&
                Target(items[1]) == name)
                yield return new(items[1]);
            foreach (var child in items)
                foreach (var reference in Visit(child)) yield return reference;
        }
        IEnumerable<Reference> VisitForm(Expression form)
        {
            if (form == excluding || form.Items is not { Count: > 0 } fields) yield break;
            switch (fields[0].Read(Text))
            {
                case "defchordsv2":
                    for (int i = 1; i + 4 < fields.Count; i += 5)
                    {
                        foreach (var r in Visit(fields[i + 1])) yield return r;
                        if (fields[i + 4].Items is { } disabled)
                            foreach (var token in disabled.Where(t => Target(t) == name))
                                yield return new(token, disabled.Select(Target).ToArray());
                    }
                    break;
                case "platform" or "environment":
                    foreach (var nested in fields.Skip(2))
                        foreach (var reference in VisitForm(nested))
                            yield return reference;
                    break;
                case "deflayer" or "deflayermap" or "defalias" or "defvar" or "defvirtualkeys" or "deffakekeys" or "deftemplate":
                    foreach (var child in fields.Skip(1))
                        foreach (var reference in Visit(child)) yield return reference;
                    break;
            }
        }
        return _forms.SelectMany(VisitForm);
    }

    public int ExternalLayerReferences(int index) =>
        References(LayerNames[index], Forms("deflayer").ElementAt(index)).Count();

    public Keymap RenameLayer(int index, string newName)
    {
        string old = LayerNames[index];
        if (old == newName.Trim()) return this;
        newName = NewLayerName(newName);
        var tokens = References(old).Select(r => r.Token).Append(Forms("deflayer").ElementAt(index).Items![1]);
        string text = Text;
        foreach (var token in tokens.OrderByDescending(t => t.Start))
            text = NativeSyntax.ReplaceSpan(text, token, newName);
        return Parse(text);
    }

    public Keymap DeleteLayer(int index, string? replacement = null)
    {
        if (LayerNames.Count == 1) throw new FormatException("Keep at least one layer in the profile.");
        var form = Forms("deflayer").ElementAt(index);
        string name = LayerNames[index];
        var edits = new List<(Expression Token, string Value)> { (form, "") };
        foreach (var reference in References(name, excluding: form))
        {
            if (replacement == name || replacement == null || !LayerNames.Contains(replacement))
                throw new FormatException($"Choose a remaining layer for references to {name}.");
            // A disabled-layer list may already contain the replacement.
            bool redundant = reference.DisabledLayers?.Contains(replacement) == true;
            edits.Add((reference.Token, redundant ? "" : replacement));
        }
        string text = Text;
        foreach (var (token, value) in edits.OrderByDescending(e => e.Token.Start))
            text = text.Remove(token.Start, token.End - token.Start).Insert(token.Start, value);
        return Parse(text);
    }

    public static string? ActionBadge(string action)
    {
        string? head = NativeAction.Parts(action).FirstOrDefault();
        return head switch
        {
            "fork" or "switch" => "OVR",
            "layer-toggle" or "layer-while-held" or "layer-switch" => "LYR",
            "tap-dance" or "tap-dance-eager" => "TD",
            "macro" => "M",
            _ when head?.StartsWith("macro-", StringComparison.Ordinal) == true => "M",
            _ when head?.StartsWith("tap-hold", StringComparison.Ordinal) == true => "TH",
            _ => null
        };
    }

    public string? BindingBadge(string action)
    {
        var seen = new HashSet<string>();
        while (action.StartsWith('@') && seen.Add(action))
        {
            var entry = AliasEntries().FirstOrDefault(a => a.Name.Read(Text) == action[1..]);
            if (entry.Action == null) return null;
            action = entry.Action.Read(Text);
        }
        return ActionBadge(action);
    }
}
