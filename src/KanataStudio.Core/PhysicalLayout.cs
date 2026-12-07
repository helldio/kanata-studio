using System.Text.Json.Serialization;

namespace KanataStudio.Core;

public enum LayoutPreset { Ansi60, Iso, Tenkeyless, Split, Ansi75, FullSize, Abnt2_75, Abnt2FullSize, ThinkPadAbnt, Ansi65 }
public enum PhysicalComponent { Key, Fn, FingerprintReader, TrackPoint }

public sealed record IsoEnterGeometry
{
    public required double TopWidth { get; init; }
    public required double BottomWidth { get; init; }
}

public sealed record PhysicalKey
{
    public string? KeyCode { get; init; }
    public string? Label { get; init; }
    public required double X { get; init; }
    public required double Y { get; init; }
    public required double W { get; init; }
    public required double H { get; init; }
    public IsoEnterGeometry? IsoEnter { get; init; }
    public IReadOnlyList<string>? Aliases { get; init; }
    public string? SecondaryLabel { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public PhysicalComponent Component { get; init; }
}

public sealed record SplitBackspaceVariant
{
    public required IReadOnlyList<IReadOnlyList<string>> WhenSourceHas { get; init; }
    public required IReadOnlyList<PhysicalKey> TopRow { get; init; }
}

public sealed record PlacedKey(int Index, double Left, double Width)
{
    public double Top { get; init; }
    public double Height { get; init; } = 1;
    public double LowerInset { get; init; }
    public int RowSpan { get; init; } = 1;
    public string KeyName { get; init; } = "";
    public string? Legend { get; init; }
    public string? SecondaryLegend { get; init; }
    public PhysicalComponent Component { get; init; }
}

public sealed record PhysicalRow(IReadOnlyList<PlacedKey> Keys, bool IsCustom = false, double Height = 1);

public sealed record PhysicalLayout
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public required IReadOnlyList<PhysicalKey> Keys { get; init; }
    public SplitBackspaceVariant? SplitBackspace { get; init; }

    public override string ToString() => Name;

    public static LayoutPreset Infer(IReadOnlyList<SourceKey> keys)
    {
        var names = keys.Select(key => key.Name.ToLowerInvariant()).ToArray();
        bool iso = names.Any(name => name is "102d" or "nubs" or "ro" or "intlbackslash");
        if (names.Any(name => name is "nlck" or "nlk" or "numlock" or "kp/" or "kp*" or "kp-" or "kp+" or "kp." or "kp," or "kprt"
            || name is ['k', 'p', >= '0' and <= '9'] || name.StartsWith("numpad", StringComparison.Ordinal)))
            return iso ? LayoutPreset.Abnt2FullSize : LayoutPreset.FullSize;
        if (iso) return LayoutPreset.Iso;
        var ansi75 = PhysicalLayoutCatalog.GetEmbedded(LayoutPreset.Ansi75);
        if (names.Length == ansi75.Keys.Count(key => key.KeyCode != null) &&
            names.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(ansi75.Keys.Select(key => key.KeyCode).OfType<string>()))
            return LayoutPreset.Ansi75;
        if (names.Any(name => name is "f1" or "f2" or "f3" or "f4" or "f5" or "f6" or "f7" or "f8" or "f9" or "f10" or "f11" or "f12"
            or "prnt" or "prtsc" or "printscreen" or "slck" or "scrlck" or "scrolllock" or "pause" or "break" or "brk"
            or "ins" or "insert" or "del" or "delete" or "home" or "end" or "pgup" or "pageup" or "pgdn" or "pagedown"
            or "up" or "down" or "left" or "lft" or "rght" or "arrowup" or "arrowdown" or "arrowleft" or "arrowright"))
            return LayoutPreset.Tenkeyless;
        return LayoutPreset.Ansi60;
    }

    public static IReadOnlyList<PhysicalRow> Arrange(IReadOnlyList<SourceKey> keys, LayoutPreset preset) =>
        PhysicalLayoutCatalog.GetEmbedded(preset).Arrange(keys);

    public IReadOnlyList<PhysicalRow> Arrange(IReadOnlyList<SourceKey> keys)
    {
        var indexed = Enumerable.Range(0, keys.Count).ToArray();
        var used = new HashSet<int>();
        var firstByCode = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var byName = indexed.ToLookup(i => keys[i].Name, StringComparer.OrdinalIgnoreCase);
        var caps = SplitBackspace is { } variant && variant.WhenSourceHas.All(group => group.Any(byName.Contains))
            ? variant.TopRow.Concat(Keys.Where(key => key.Y is < 0 or >= 1)).ToArray()
            : Keys;

        double left = Math.Min(0, caps.Min(key => key.X));
        double top = Math.Min(0, caps.Min(key => key.Y));
        double bottom = caps.Max(key => key.Y - top + key.H);

        // Each occupied band starts on a whole unit. Represent an empty gap with one taller row.
        var bands = caps.GroupBy(key => Math.Floor(key.Y - top)).OrderBy(group => group.Key).ToArray();
        var rows = new List<PhysicalRow>();
        if (bands[0].Key > 0) rows.Add(new([], Height: bands[0].Key));
        for (int row = 0; row < bands.Length; row++)
        {
            var band = bands[row];
            double next = row + 1 < bands.Length ? bands[row + 1].Key : Math.Max(band.Key + 1, bottom);
            var placements = new List<PlacedKey>();
            foreach (var key in band)
            {
                string? code = key.KeyCode;
                int index = -1;
                if (code != null)
                {
                    var matches = byName[code].Concat((key.Aliases ?? []).SelectMany(alias => byName[alias]));
                    index = matches.FirstOrDefault(i => !used.Contains(i), -1);
                    if (index < 0) index = firstByCode.GetValueOrDefault(code, -1);
                    if (index >= 0)
                    {
                        used.Add(index);
                        firstByCode.TryAdd(code, index);
                    }
                }

                double y = key.Y - top;
                int span = 1;
                while (row + span < bands.Length && bands[row + span].Key < y + key.H) span++;
                placements.Add(new(index, key.X - left, key.W)
                {
                    Top = y - band.Key,
                    Height = key.H,
                    RowSpan = span,
                    LowerInset = key.IsoEnter is { } iso ? iso.TopWidth - iso.BottomWidth : 0,
                    KeyName = index >= 0 ? keys[index].Name : code ?? "",
                    Legend = key.Label,
                    SecondaryLegend = key.SecondaryLabel,
                    Component = key.Component
                });
            }
            rows.Add(new(placements, Height: next - band.Key));
        }

        foreach (var extra in indexed.Where(i => !used.Contains(i)).Chunk(14))
            rows.Add(new(extra.Select((index, col) => new PlacedKey(index, col, 1)).ToArray(), true));
        return rows;
    }
}
