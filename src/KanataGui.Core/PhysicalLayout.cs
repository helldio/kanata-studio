using System.Globalization;

namespace KanataGui.Core;

public enum LayoutPreset { Ansi60, Iso, Tenkeyless, Split, Ansi75, FullSize, Abnt2_75, Abnt2FullSize, ThinkPadAbnt }
public enum PhysicalComponent { Key, Fn, FingerprintReader, TrackPoint }

public sealed record PlacedKey(int Index, double Left, double Width)
{
    public double Top { get; init; }
    public double Height { get; init; } = 1;
    public double LowerInset { get; init; }
    public int RowSpan => (int)Math.Ceiling(Top + Height);
    public string KeyName { get; init; } = "";
    public string? Legend { get; init; }
    public string? SecondaryLegend { get; init; }
    public PhysicalComponent Component { get; init; }
}
public sealed record PhysicalRow(IReadOnlyList<PlacedKey> Keys, bool IsCustom = false);

public static class PhysicalLayout
{
    private const string RightAlt = "ralt|altgr|AltRight|\u2387\u203a|\u2325\u203a|\u21ee";
    private static readonly string[] Ansi =
    [
        "grv 1 2 3 4 5 6 7 8 9 0 - = bspc",
        "tab q w e r t y u i o p [ ] bksl",
        "caps a s d f g h j k l ; ' ret",
        "lsft z x c v b n m , . / rsft",
        $"lctl lmet lalt spc {RightAlt} rmet menu rctl"
    ];

    // @ sets a column in key units. Slot fields are names, width, height, and vertical offset.
    private static readonly string[] IsoMain =
    [
        Ansi[0],
        "tab q w e r t y u i o p [ ] ret:1.5:2",
        "caps a s d f g h j k l ; ' bksl:1",
        "lsft:1.25 nubs|102d|IntlBackslash z x c v b n m , . / ro rsft:1.75",
        Ansi[4]
    ];
    private static readonly string[] Split =
    [
        "grv 1 2 3 4 5 @7 6 7 8 9 0 - = bspc:1",
        "tab:1 q w e r t @7 y u i o p [ ] bksl:1",
        "caps:1 a s d f g @7 h j k l ; ' ret:2",
        "lsft:1 z x c v b @7 n m , . / rsft:3",
        $"lctl:1 lmet:1 lalt:1 spc:3 @7 spc:3 {RightAlt} rmet menu rctl"
    ];
    private const string FunctionKeys = "f1 f2 f3 f4 f5 f6 f7 f8 f9 f10 f11 f12";
    private const string PrintScreen = "prnt|prtsc|PrintScreen";
    private static readonly string[] ThinkPad =
    [
        $"esc|Escape {FunctionKeys} {PrintScreen} ins|Insert del|Delete",
        Ansi[0] + " home",
        Ansi[1] + " end",
        Ansi[2] + " pgup|PageUp",
        Ansi[3].Replace("rsft", "rsft:1.75") + " up|ArrowUp pgdn|PageDown",
        $"lctl lmet lalt spc:5.25 {RightAlt}:1 rmet:1 menu:1 rctl:1 left|lft|ArrowLeft down|ArrowDown rght|ArrowRight"
    ];
    // ! identifies hardware shown on the board without a source binding.
    private static readonly string[] ThinkPadAbnt =
    [
        "esc|Escape:1.2 f1:0.82 f2:0.82 f3:0.82 f4:0.82 @4.63 f5:0.82 f6:0.82 f7:0.82 f8:0.82 @8.06 f9:0.82 f10:0.82 f11:0.82 f12:0.82 @11.49 home:0.8 end:0.8 ins|Insert:0.8 del|Delete:1.2",
        Ansi[0],
        "tab:1.5 q w e r t y u i o p [ ] ret:1.5:2",
        "caps:1.75 a s d f g h j k l ; ' bksl:1 @6.7 !TrackPoint:0.1:0.1:0.95",
        "lsft:1.25 nubs|102d|IntlBackslash z x c v b n m , . / rsft:2.75",
        $"lctl:1.1:0.9 !Fn:1.2:0.9 lmet:1:0.9 lalt:1:0.9 spc:5.1:0.9 {RightAlt}:0.85:0.9 ro|IntlRo:0.85:0.9 !FingerprintReader:0.9:0.9 " +
            "pgup|PageUp:1:0.5 up|ArrowUp:1:0.5 pgdn|PageDown:1:0.5 @12 left|lft|ArrowLeft:1:0.5:0.5 down|ArrowDown:1:0.5:0.5 rght|ArrowRight:1:0.5:0.5"
    ];

    // These are printed legends. Source tokens are the positions Kanata expects.
    private static readonly Dictionary<string, string> ThinkPadAbntLegends = new()
    {
        ["grv"] = "' \"", ["1"] = "1 ! ¹", ["2"] = "2 @ ²", ["3"] = "3 # ³", ["4"] = "4 $ £",
        ["5"] = "5 % ¢", ["6"] = "6 ¨ ¬", ["7"] = "7 &", ["8"] = "8 *", ["9"] = "9 (", ["0"] = "0 )",
        ["-"] = "- _", ["="] = "= + §", ["["] = "´ `", ["]"] = "[ { ª", [";"] = "Ç", ["'"] = "~ ^",
        ["bksl"] = "] } º", ["nubs"] = "\\ |", [","] = ", <", ["."] = ". >", ["/"] = "; :", ["ro"] = "/ ? °",
        ["bspc"] = "Backspace", ["caps"] = "CapsLock", ["ret"] = "Enter", ["lsft"] = "Shift", ["rsft"] = "Right Shift",
        ["lctl"] = "Ctrl", ["lmet"] = "Win", ["lalt"] = "Alt", ["spc"] = "Space", ["ralt"] = "AltGr",
        ["del"] = "Delete", ["pgup"] = "PgUp", ["pgdn"] = "PgDn",
        ["up"] = "↑", ["left"] = "←", ["down"] = "↓", ["rght"] = "→"
    };
    private static readonly Dictionary<string, string> ThinkPadAbntSecondaryLegends = new()
    {
        ["esc"] = "FnLock with indicator", ["f1"] = "Speaker mute", ["f2"] = "Volume down", ["f3"] = "Volume up",
        ["f4"] = "Microphone mute with indicator", ["f5"] = "Brightness down", ["f6"] = "Brightness up",
        ["f7"] = "Display switching icon", ["f8"] = "Mode", ["f9"] = "PrtSc", ["f10"] = "Capture icon",
        ["f11"] = "Overlapping-window icon", ["f12"] = "Copilot-style icon", ["spc"] = "Keyboard illumination icon"
    };
    private static readonly string[] Tkl =
    [
        $"esc|Escape @2 f1 f2 f3 f4 @6.5 f5 f6 f7 f8 @11 f9 f10 f11 f12 @15.5 {PrintScreen} slck|scrlck|ScrollLock pause|break|brk",
        Ansi[0] + " @15.5 ins|Insert home pgup|PageUp",
        Ansi[1] + " @15.5 del|Delete end pgdn|PageDown",
        Ansi[2],
        Ansi[3] + " @16.5 up|ArrowUp",
        Ansi[4] + " @15.5 left|lft|ArrowLeft down|ArrowDown rght|ArrowRight"
    ];
    private static readonly string[] IsoTkl =
    [
        Tkl[0],
        IsoMain[0] + " @15.5 ins|Insert home pgup|PageUp",
        IsoMain[1] + " @15.5 del|Delete end pgdn|PageDown",
        IsoMain[2],
        IsoMain[3] + " @16.5 up|ArrowUp",
        IsoMain[4] + " @15.5 left|lft|ArrowLeft down|ArrowDown rght|ArrowRight"
    ];
    private static readonly string[] Iso75 =
    [
        ThinkPad[0],
        IsoMain[0] + " home",
        IsoMain[1] + " @15 pgup|PageUp",
        IsoMain[2] + " @15 pgdn|PageDown",
        IsoMain[3] + " end",
        $"lctl lmet lalt spc {RightAlt}:1 rmet|menu:1 rctl:1 left|lft|ArrowLeft up|ArrowUp:1:0.5 @14 down|ArrowDown:1:0.5:0.5 rght|ArrowRight"
    ];
    private static string[] WithNumpad(string[] rows) =>
    [
        rows[0],
        rows[1] + " @19 nlck|nlk|NumLock kp/|NumpadDivide kp*|NumpadMultiply kp-|NumpadSubtract",
        rows[2] + " @19 kp7|Numpad7 kp8|Numpad8 kp9|Numpad9 kp+|NumpadAdd:1:2",
        rows[3] + " @19 kp4|Numpad4 kp5|Numpad5 kp6|Numpad6",
        rows[4] + " @19 kp1|Numpad1 kp2|Numpad2 kp3|Numpad3 kprt|NumpadEnter:1:2",
        rows[5] + " @19 kp0|Numpad0:2 kp.|NumpadDecimal"
    ];
    private static readonly string[] FullSize = WithNumpad(Tkl);
    private static readonly string[] IsoFullSize =
    [
        IsoTkl[0],
        IsoTkl[1] + " @19 nlck|nlk|NumLock kp/|NumpadDivide kp*|NumpadMultiply kp-|NumpadSubtract",
        IsoTkl[2] + " @19 kp7|Numpad7 kp8|Numpad8 kp9|Numpad9 kp+|NumpadAdd",
        IsoTkl[3] + " @19 kp4|Numpad4 kp5|Numpad5 kp6|Numpad6 kp.|NumpadDecimal",
        IsoTkl[4] + " @19 kp1|Numpad1 kp2|Numpad2 kp3|Numpad3 kprt|NumpadEnter:1:2",
        IsoTkl[5] + " @19 kp0|Numpad0:2 kp,"
    ];

    public static LayoutPreset Infer(IReadOnlyList<SourceKey> keys)
    {
        var names = keys.Select(key => key.Name.ToLowerInvariant()).ToArray();
        bool iso = names.Any(name => name is "102d" or "nubs" or "ro" or "intlbackslash");
        if (names.Any(name => name is "nlck" or "nlk" or "numlock" or "kp/" or "kp*" or "kp-" or "kp+" or "kp." or "kp," or "kprt"
            || name is ['k', 'p', >= '0' and <= '9'] || name.StartsWith("numpad", StringComparison.Ordinal)))
            return iso ? LayoutPreset.Abnt2FullSize : LayoutPreset.FullSize;
        if (iso) return LayoutPreset.Iso;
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
        var used = new HashSet<int>();
        var byName = indexed.ToLookup(i => keys[i].Name, StringComparer.OrdinalIgnoreCase);
        string[] rows = preset switch
        {
            LayoutPreset.Iso => IsoTkl,
            LayoutPreset.Abnt2_75 => Iso75,
            LayoutPreset.Abnt2FullSize => IsoFullSize,
            LayoutPreset.ThinkPadAbnt => ThinkPadAbnt,
            LayoutPreset.Ansi75 => ThinkPad,
            LayoutPreset.Tenkeyless => Tkl,
            LayoutPreset.FullSize => FullSize,
            LayoutPreset.Split => Split,
            _ when (byName.Contains("esc") || byName.Contains("Escape")) && byName.Contains("grv") =>
                ["esc|Escape 1 2 3 4 5 6 7 8 9 0 - = bspc:1 grv", .. Ansi.Skip(1)],
            _ => [Ansi[0].Replace("grv ", "esc|Escape|grv "), .. Ansi.Skip(1)]
        };
        bool thinkPadAbnt = preset == LayoutPreset.ThinkPadAbnt;
        bool iso = thinkPadAbnt || preset is LayoutPreset.Iso or LayoutPreset.Abnt2_75 or LayoutPreset.Abnt2FullSize;
        foreach (string slots in rows)
        {
            double left = 0;
            var row = new List<PlacedKey>();
            foreach (string slot in slots.Split(' '))
            {
                if (slot[0] == '@')
                {
                    left = double.Parse(slot.AsSpan(1), CultureInfo.InvariantCulture);
                    continue;
                }

                var parts = slot.Split(':');
                var alternatives = parts[0].Split('|');
                string name = alternatives[0];
                double width = parts.Length > 1 ? double.Parse(parts[1], CultureInfo.InvariantCulture) : Keymap.KeyWidth(name);
                double height = parts.Length > 2 ? double.Parse(parts[2], CultureInfo.InvariantCulture) : 1;
                double top = parts.Length > 3 ? double.Parse(parts[3], CultureInfo.InvariantCulture) : 0;
                if (name.StartsWith('!'))
                {
                    row.Add(new(-1, left, width)
                    {
                        Height = height, Top = top, Component = Enum.Parse<PhysicalComponent>(name[1..])
                    });
                    left += width;
                    continue;
                }
                var matches = alternatives.SelectMany(n => byName[n]);
                int index = matches.FirstOrDefault(i => !used.Contains(i), -1);
                // Both split thumb clusters expose Space from the same defsrc.
                if (index < 0 && preset == LayoutPreset.Split) index = matches.FirstOrDefault(-1);
                if (index >= 0) used.Add(index);
                row.Add(new(index, left, width)
                {
                    Height = height, Top = top, LowerInset = iso && name == "ret" ? 0.25 : 0,
                    KeyName = index >= 0 ? keys[index].Name : name,
                    Legend = thinkPadAbnt ? ThinkPadAbntLegends.GetValueOrDefault(name,
                        char.ToUpperInvariant(name[0]) + name[1..]) : null,
                    SecondaryLegend = thinkPadAbnt ? ThinkPadAbntSecondaryLegends.GetValueOrDefault(name) : null
                });
                left += width;
            }
            result.Add(new(row));
        }
        foreach (var extra in indexed.Where(i => !used.Contains(i)).Chunk(14))
            result.Add(new(extra.Select((index, col) => new PlacedKey(index, col, 1)).ToArray(), true));
        return result;
    }
}
