namespace KanataGui.Core;

public enum LayoutPreset { Ansi60, Iso, Tenkeyless, Split }
public sealed record PlacedKey(int Index, double Left, double Width);
public sealed record PhysicalRow(IReadOnlyList<PlacedKey> Keys, bool IsCustom = false);

public static class PhysicalLayout
{
    private static readonly string[] Ansi =
    [
        "grv 1 2 3 4 5 6 7 8 9 0 - = bspc",
        "tab q w e r t y u i o p [ ] bksl",
        "caps a s d f g h j k l ; ' ret",
        "lsft z x c v b n m , . / rsft",
        "lctl lmet lalt spc ralt rmet menu rctl"
    ];

    public static LayoutPreset Infer(IReadOnlyList<SourceKey> keys)
    {
        if (keys.Any(k => k.Name is "102d" or "nubs" or "ro" or "IntlBackslash")) return LayoutPreset.Iso;
        if (keys.Any(k => k.Name is "f1" or "f12" or "prnt" or "ins" or "pgup")) return LayoutPreset.Tenkeyless;
        return LayoutPreset.Ansi60;
    }

    public static IReadOnlyList<PhysicalRow> Arrange(IReadOnlyList<SourceKey> keys, LayoutPreset preset)
    {
        var result = new List<PhysicalRow>();
        var indexed = Enumerable.Range(0, keys.Count).ToArray();
        if (preset == LayoutPreset.Split)
        {
            var sourceRows = indexed.GroupBy(i => keys[i].Row).Select(g => g.ToArray()).ToArray();
            var splitRows = sourceRows.Length == 1 ? indexed.Chunk(12) : sourceRows;
            foreach (var row in splitRows)
                result.Add(new(row.Select((index, col) =>
                    new PlacedKey(index, col + (col >= (row.Length + 1) / 2 ? 0.8 : 0), 1)).ToArray()));
            return result;
        }

        string[] rows = preset switch
        {
            LayoutPreset.Iso => [Ansi[0], "tab q w e r t y u i o p [ ]", "caps a s d f g h j k l ; ' bksl ret",
                "lsft 102d|nubs|IntlBackslash z x c v b n m , . / ro rsft", Ansi[4]],
            LayoutPreset.Tenkeyless => ["esc ~ f1 f2 f3 f4 ~ f5 f6 f7 f8 ~ f9 f10 f11 f12 ~ prnt slck pause",
                Ansi[0] + " ~ ins home pgup", Ansi[1] + " ~ del end pgdn", Ansi[2],
                Ansi[3] + " ~ ~ ~ up", Ansi[4] + " ~ left down rght"],
            _ => [Ansi[0].Replace("grv ", "grv|esc "), .. Ansi.Skip(1)]
        };
        var used = new HashSet<int>();
        var byName = indexed.ToLookup(i => keys[i].Name);
        foreach (string pattern in rows)
        {
            double left = 0;
            var row = new List<PlacedKey>();
            foreach (string slot in pattern.Split(' '))
            {
                if (slot == "~") { left += 0.5; continue; }
                var alternatives = slot.Split('|');
                double width = Keymap.KeyWidth(alternatives[0]);
                if (preset == LayoutPreset.Iso && slot == "lsft") width = 1.25;
                int index = alternatives.SelectMany(n => byName[n]).FirstOrDefault(-1);
                if (index >= 0 && used.Add(index)) row.Add(new(index, left, width));
                left += width;
            }
            if (row.Count > 0) result.Add(new(row));
        }
        foreach (var extra in indexed.Where(i => !used.Contains(i)).Chunk(14))
            result.Add(new(extra.Select((index, col) => new PlacedKey(index, col, 1)).ToArray(), true));
        return result;
    }
}
