using System.Globalization;

namespace KanataGui.Core;

public enum LayoutPreset { Ansi60, Iso, Tenkeyless, Split, Ansi75, FullSize }
public sealed record PlacedKey(int Index, double Left, double Width)
{
    public int RowSpan { get; init; } = 1;
    public string KeyName { get; init; } = "";
    public bool IsIsoEnter { get; init; }
}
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

    // @ sets a column in key units. A slot can specify width and row span after its names.
    private const string FunctionKeys = "f1 f2 f3 f4 f5 f6 f7 f8 f9 f10 f11 f12";
    private const string PrintScreen = "prnt|prtsc|PrintScreen";
    private static readonly string[] ThinkPad =
    [
        $"esc|Escape {FunctionKeys} {PrintScreen} ins|Insert del|Delete",
        Ansi[0] + " home",
        Ansi[1] + " end",
        Ansi[2] + " pgup|PageUp",
        Ansi[3].Replace("rsft", "rsft:1.75") + " up|ArrowUp pgdn|PageDown",
        "lctl lmet lalt spc:5.25 ralt:1 rmet:1 menu:1 rctl:1 left|lft|ArrowLeft down|ArrowDown rght|ArrowRight"
    ];
    private static readonly string[] Tkl =
    [
        $"esc|Escape @2 f1 f2 f3 f4 @6.5 f5 f6 f7 f8 @11 f9 f10 f11 f12 @15.5 {PrintScreen} slck|scrlck|ScrollLock pause|break|brk",
        Ansi[0] + " @15.5 ins|Insert home pgup|PageUp",
        Ansi[1] + " @15.5 del|Delete end pgdn|PageDown",
        Ansi[2],
        Ansi[3] + " @16.5 up|ArrowUp",
        Ansi[4] + " @15.5 left|lft|ArrowLeft down|ArrowDown rght|ArrowRight"
    ];
    private static readonly string[] FullSize =
    [
        Tkl[0],
        Tkl[1] + " @19 nlck|nlk|NumLock kp/|NumpadDivide kp*|NumpadMultiply kp-|NumpadSubtract",
        Tkl[2] + " @19 kp7|Numpad7 kp8|Numpad8 kp9|Numpad9 kp+|NumpadAdd:1:2",
        Tkl[3] + " @19 kp4|Numpad4 kp5|Numpad5 kp6|Numpad6",
        Tkl[4] + " @19 kp1|Numpad1 kp2|Numpad2 kp3|Numpad3 kprt|NumpadEnter:1:2",
        Tkl[5] + " @19 kp0|Numpad0:2 kp.|NumpadDecimal"
    ];

    public static LayoutPreset Infer(IReadOnlyList<SourceKey> keys)
    {
        var names = keys.Select(key => key.Name.ToLowerInvariant()).ToArray();
        if (names.Any(name => name is "nlck" or "nlk" or "numlock" or "kp/" or "kp*" or "kp-" or "kp+" or "kp." or "kprt"
            || name is ['k', 'p', >= '0' and <= '9'] || name.StartsWith("numpad", StringComparison.Ordinal)))
            return LayoutPreset.FullSize;
        if (names.Any(name => name is "102d" or "nubs" or "ro" or "intlbackslash")) return LayoutPreset.Iso;
        if (names.Any(name => name is "f1" or "f2" or "f3" or "f4" or "f5" or "f6" or "f7" or "f8" or "f9" or "f10" or "f11" or "f12"
            or "prnt" or "prtsc" or "printscreen" or "slck" or "scrlck" or "scrolllock" or "pause" or "break" or "brk"
            or "ins" or "insert" or "del" or "delete" or "home" or "end" or "pgup" or "pageup" or "pgdn" or "pagedown"
            or "up" or "down" or "left" or "lft" or "rght" or "arrowup" or "arrowdown" or "arrowleft" or "arrowright"))
            return LayoutPreset.Tenkeyless;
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

        var used = new HashSet<int>();
        var byName = indexed.ToLookup(i => keys[i].Name, StringComparer.OrdinalIgnoreCase);
        string[] rows = preset switch
        {
            LayoutPreset.Iso => [$"esc|Escape {FunctionKeys} {PrintScreen} slck|scrlck|ScrollLock pause|break|brk",
                Ansi[0], "tab q w e r t y u i o p [ ] ret:1.5:2",
                "caps a s d f g h j k l ; ' bksl:0.75",
                "lsft:1.25 nubs|102d|IntlBackslash z x c v b n m , . / ro rsft:1.75", Ansi[4]],
            LayoutPreset.Ansi75 => ThinkPad,
            LayoutPreset.Tenkeyless => Tkl,
            LayoutPreset.FullSize => FullSize,
            _ when (byName.Contains("esc") || byName.Contains("Escape")) && byName.Contains("grv") =>
                ["esc|Escape 1 2 3 4 5 6 7 8 9 0 - = bspc:1 grv", .. Ansi.Skip(1)],
            _ => [Ansi[0].Replace("grv ", "esc|Escape|grv "), .. Ansi.Skip(1)]
        };
        int occupiedThrough = -1;
        for (int rowIndex = 0; rowIndex < rows.Length; rowIndex++)
        {
            double left = 0;
            var row = new List<PlacedKey>();
            foreach (string slot in rows[rowIndex].Split(' '))
            {
                if (slot[0] == '@')
                {
                    left = double.Parse(slot.AsSpan(1), CultureInfo.InvariantCulture);
                    continue;
                }

                var parts = slot.Split(':');
                var alternatives = parts[0].Split('|');
                double width = parts.Length > 1 ? double.Parse(parts[1], CultureInfo.InvariantCulture) : Keymap.KeyWidth(alternatives[0]);
                int rowSpan = parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 1;
                int index = alternatives.SelectMany(n => byName[n]).FirstOrDefault(i => !used.Contains(i), -1);
                if (index >= 0 || preset is LayoutPreset.Ansi75 or LayoutPreset.Tenkeyless or LayoutPreset.FullSize or LayoutPreset.Iso)
                {
                    if (index >= 0) used.Add(index);
                    row.Add(new(index, left, width) { RowSpan = rowSpan, KeyName = index >= 0 ? keys[index].Name : alternatives[0], IsIsoEnter = preset == LayoutPreset.Iso && alternatives[0] == "ret" });
                    occupiedThrough = Math.Max(occupiedThrough, rowIndex + rowSpan - 1);
                }
                left += width;
            }
            if (rowIndex <= occupiedThrough) result.Add(new(row));
        }
        foreach (var extra in indexed.Where(i => !used.Contains(i)).Chunk(14))
            result.Add(new(extra.Select((index, col) => new PlacedKey(index, col, 1)).ToArray(), true));
        return result;
    }
}
