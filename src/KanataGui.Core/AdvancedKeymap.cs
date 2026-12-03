namespace KanataGui.Core;

public sealed record AliasBinding(string Name, string Action);
public sealed record Chord(string[] Keys, string Action, string Timeout, string Release, string[] DisabledLayers)
{
    public string[] Fields => [NativeAction.List(Keys), NativeAction.Single(Action),
        NativeAction.Positive(Timeout), Release, NativeAction.List(DisabledLayers)];
}

public sealed partial class Keymap
{
    public string Newline => Text.Contains("\r\n") ? "\r\n" : "\n";
    private IEnumerable<Expression> Forms(string name) =>
        _forms.Where(f => f.Items![0].Read(Text) == name);

    private IEnumerable<(Expression Name, Expression Action)> AliasEntries()
    {
        foreach (var form in Forms("defalias"))
        {
            var fields = form.Items!;
            for (int i = 1; i + 1 < fields.Count; i += 2)
                yield return (fields[i], fields[i + 1]);
        }
    }

    public IReadOnlyList<AliasBinding> Aliases => AliasEntries()
        .Select(a => new AliasBinding(a.Name.Read(Text), a.Action.Read(Text))).ToArray();

    public Keymap SetAlias(string name, string action)
    {
        var entry = AliasEntries().FirstOrDefault(a => a.Name.Read(Text) == name);
        if (entry.Action == null) throw new FormatException($"Unknown alias @{name}.");
        return Replace(entry.Action, NativeAction.Single(action));
    }

    public Keymap AddAlias(string name, string action, string? beforeAlias = null)
    {
        NativeAction.Atom(name);
        if (name.StartsWith('@')) throw new FormatException("Enter the alias name without @.");
        if (Aliases.Any(a => a.Name == name)) throw new FormatException($"Alias @{name} already exists.");
        action = NativeAction.Single(action);
        var before = AliasEntries().FirstOrDefault(a => a.Name.Read(Text) == beforeAlias);
        if (before.Name != null)
            return Parse(Text.Insert(before.Name.Start, $"{name} {action}{Newline}  "));
        return AppendForm($"(defalias {name} {action})");
    }

    private Keymap AppendForm(string form) =>
        Parse(Text + (Text.EndsWith('\n') ? Newline : Newline + Newline) + form + Newline);

    public IReadOnlyList<string> LayerRoles(string name)
    {
        var roles = new List<string>();
        if (name == LayerNames[0]) roles.Add("Base");
        void Visit(Expression expression)
        {
            if (expression.Items is not { } items) return;
            if (items.Count == 2 && items[1].Read(Text) == name)
            {
                string? role = items[0].Read(Text) switch
                {
                    "layer-toggle" or "layer-while-held" => "Momentary",
                    "layer-switch" => "Permanent",
                    _ => null
                };
                if (role != null && !roles.Contains(role)) roles.Add(role);
            }
            foreach (var item in items) Visit(item);
        }
        foreach (var form in _forms) Visit(form);
        return roles;
    }

    private Expression? ChordForm()
    {
        var forms = Forms("defchordsv2").ToArray();
        if (forms.Length > 1 || forms.Length == 1 && (forms[0].Items!.Count - 1) % 5 != 0)
            throw new FormatException("Expected one defchordsv2 block containing five fields per combo.");
        return forms.FirstOrDefault();
    }

    public IReadOnlyList<Chord> Chords
    {
        get
        {
            var fields = ChordForm()?.Items;
            if (fields == null) return [];
            var chords = new List<Chord>();
            for (int i = 1; i < fields.Count; i += 5)
            {
                if (fields[i].Items == null || fields[i + 4].Items == null)
                    throw new FormatException("The combo editor requires literal key and layer lists.");
                chords.Add(new Chord(NativeAction.Parts(fields[i].Read(Text)), fields[i + 1].Read(Text),
                    fields[i + 2].Read(Text), fields[i + 3].Read(Text), NativeAction.Parts(fields[i + 4].Read(Text))));
            }
            return chords;
        }
    }

    public string ChordText(int index, bool wholeForm = false)
    {
        var form = ChordForm()!;
        var fields = form.Items!;
        return wholeForm ? form.Read(Text) : Text[fields[1 + 5 * index].Start..fields[5 + 5 * index].End];
    }

    public bool ConcurrentTapHold => ConfigValue("concurrent-tap-hold")?.Read(Text) is "yes" or "true";

    private Expression? ConfigValue(string name) => ConfigEntry(name)?.Value;

    private (Expression Key, Expression Value)? ConfigEntry(string name)
    {
        foreach (var form in Forms("defcfg"))
            for (int i = 1; i + 1 < form.Items!.Count; i += 2)
                if (form.Items[i].Read(Text) == name) return (form.Items[i], form.Items[i + 1]);
        return null;
    }

    private Keymap EnableConcurrentTapHold()
    {
        if (ConcurrentTapHold) return this;
        var value = ConfigValue("concurrent-tap-hold");
        if (value != null) return Replace(value, "yes");
        return AddConfigEntry("concurrent-tap-hold yes");
    }

    private Keymap AddConfigEntry(string entry)
    {
        var config = Forms("defcfg").FirstOrDefault();
        return config == null ? AppendForm($"(defcfg {entry})") :
            Parse(Text.Insert(config.End - 1, Newline + "  " + entry + Newline));
    }

    public Keymap SetChord(int? index, Chord chord)
    {
        if (chord.Keys.Length < 2 || chord.Keys.Distinct().Count() != chord.Keys.Length)
            throw new FormatException("Select at least two different chord keys.");
        foreach (var key in chord.Keys) NativeAction.Atom(key);
        if (chord.Release is not ("first-release" or "all-released"))
            throw new FormatException("Choose a release behavior.");
        if (chord.DisabledLayers.Except(LayerNames).Any())
            throw new FormatException("Select existing layers.");
        if (Chords.Where((_, i) => i != index).Any(c => c.Keys.ToHashSet().SetEquals(chord.Keys)))
            throw new FormatException("A combo already uses these keys.");
        var fields = chord.Fields;
        var form = ChordForm();
        Keymap edited;
        if (index is int row)
        {
            var previous = Chords[row];
            var old = form!.Items!.Skip(1 + 5 * row).Take(5).ToArray();
            string updated = Text;
            for (int i = 4; i >= 0; i--)
            {
                if (i == 0 && previous.Keys.SequenceEqual(chord.Keys) ||
                    i == 4 && previous.DisabledLayers.SequenceEqual(chord.DisabledLayers) ||
                    old[i].Read(Text) == fields[i]) continue;
                updated = NativeSyntax.ReplaceSpan(updated, old[i], fields[i]);
            }
            edited = Parse(updated);
        }
        else
        {
            string line = string.Join(" ", fields);
            edited = form == null ? AppendForm($"(defchordsv2{Newline}  {line}{Newline})") :
                Parse(Text.Insert(form.End - 1, (Text[form.End - 2] == '\n' ? "" : Newline) + "  " + line + Newline));
        }
        return edited.EnableConcurrentTapHold();
    }

    public Keymap RemoveChord(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var fields = ChordForm()!.Items!.Skip(1 + index * 5).Take(5).Reverse().ToArray();
        if (fields.Length != 5) throw new ArgumentOutOfRangeException(nameof(index));
        int start = fields[^1].Start;
        int end = fields[0].End;
        int lineStart = Text.LastIndexOf('\n', start) + 1;
        int lineEnd = Text.IndexOf('\n', end);
        if (lineEnd >= 0 && Text.AsSpan(lineStart, start - lineStart).Trim().IsEmpty &&
            Text.AsSpan(end, lineEnd - end).Trim().IsEmpty &&
            fields.Zip(fields.Skip(1)).All(pair =>
                Text.AsSpan(pair.Second.End, pair.First.Start - pair.Second.End).Trim().IsEmpty))
            return Parse(Text.Remove(lineStart, lineEnd + 1 - lineStart));
        string updated = Text;
        // Leave comments between fields and all neighbouring entries intact.
        foreach (var field in fields) updated = updated.Remove(field.Start, field.End - field.Start);
        return Parse(updated);
    }
}
