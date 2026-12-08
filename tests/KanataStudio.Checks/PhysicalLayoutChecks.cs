using KanataStudio.Core;

namespace KanataStudio.Checks;

internal static partial class Program
{
    private const string FullSizeKeys = """
        esc f1 f2 f3 f4 f5 f6 f7 f8 f9 f10 f11 f12 prnt slck pause
        grv 1 2 3 4 5 6 7 8 9 0 - = bspc ins home pgup nlck kp/ kp* kp-
        tab q w e r t y u i o p [ ] bksl del end pgdn kp7 kp8 kp9 kp+
        caps a s d f g h j k l ; ' ret kp4 kp5 kp6
        lsft z x c v b n m , . / rsft up kp1 kp2 kp3 kprt
        lctl lmet lalt spc ralt rmet menu rctl left down rght kp0 kp.
        """;

    internal static Keymap FullSizeProfile() => IdentityProfile(FullSizeKeys);

    internal static Keymap CompactProfile() => IdentityProfile("""
          grv 1 2 3 4 5 6 7 8 9 0 - = bspc
          tab q w e r t y u i o p [ ] bksl
          caps a s d f g h j k l ; ' ret
          lsft z x c v b n m , . / rsft
          lctl lmet lalt spc ralt rmet menu rctl
        """);

    internal static Keymap Abnt2Profile(LayoutPreset preset) =>
        IdentityProfile(string.Join('\n', PhysicalLayout.Arrange([], preset)
            .Select(row => string.Join(' ', row.Keys.Where(key => key.Component == PhysicalComponent.Key).Select(key => key.KeyName)))));

    private static Keymap IdentityProfile(string source) =>
        Keymap.Parse($"(defcfg process-unmapped-keys no)\n(defsrc\n{source}\n)\n(deflayer base\n{source}\n)\n");

    private static void CheckPhysicalLayouts()
    {
        var compact = CompactProfile();
        var splitBackspace = IdentityProfile("esc " + string.Join(' ', compact.Keys.Select(key => key.Name)));
        var full = FullSizeProfile();
        var tkl = Without(full, "nlck kp/ kp* kp- kp7 kp8 kp9 kp+ kp4 kp5 kp6 kp1 kp2 kp3 kprt kp0 kp.");
        var thinkPad = Without(tkl, "slck pause");

        var compactKeys = CheckPreset(compact, LayoutPreset.Ansi60, 61, 15, 5);
        var splitKeys = CheckPreset(splitBackspace, LayoutPreset.Ansi60, 62, 15, 5);
        Require(compactKeys["grv"].Key.Left == 0 && splitKeys["esc"].Key.Left == 0 && splitKeys["grv"].Key.Left == 14
            && splitKeys["bspc"].Key.Width == 1, "The 60% layout lost its Escape or split Backspace positions.");
        var laptop = CheckPreset(thinkPad, LayoutPreset.Ansi75, 85, 16, 6);
        var desktop = CheckPreset(tkl, LayoutPreset.Tenkeyless, 87, 18.5, 6);
        Require(laptop["f1"].Key.Left == 1 && laptop["up"].Key.Left == laptop["down"].Key.Left
            && laptop["up"].Row + 1 == laptop["down"].Row, "The laptop function row or inverted-T arrows are misplaced.");
        Require(desktop["f5"].Key.Left - desktop["f4"].Key.Left == 1.5 && desktop["ins"].Key.Left == desktop["del"].Key.Left
            && desktop["ins"].Row + 1 == desktop["del"].Row && desktop["up"].Key.Left == desktop["down"].Key.Left,
            "The TKL function, navigation, or arrow clusters are misplaced.");
        var numpad = CheckPreset(full, LayoutPreset.FullSize, 104, 23, 6);
        Require(numpad["nlck"].Key.Left == 19 && numpad["kp0"].Key.Width == 2 && numpad["kp+"].Key.RowSpan == 2
            && numpad["kprt"].Key.RowSpan == 2, "The full-size numpad lost its spacing or extended keys.");
        var sparse = CheckPreset(IdentityProfile("kp+ kp1"), LayoutPreset.FullSize, 104, 23, 6);
        Require(sparse["kp1"].Row == sparse["kp+"].Row + 2, "A sparse profile collapsed a row occupied by a tall numpad key.");

        foreach (var preset in new[] { LayoutPreset.Ansi75, LayoutPreset.Tenkeyless, LayoutPreset.FullSize })
        {
            var rows = PhysicalLayout.Arrange(compact.Keys, preset);
            Require(rows[0].Keys.Any(key => key.KeyName == "esc" && key.Index == -1)
                && Enumerable.Range(1, 12).All(n => rows[0].Keys.Any(key => key.KeyName == $"f{n}" && key.Index == -1))
                && rows[1].Keys.Any(key => key.KeyName == "grv"), $"{preset} lost its unmapped function row.");
        }
        var template = Keymap.Create();
        Require(template.Keys.Count == 85 && PhysicalLayout.Infer(template.Keys) == LayoutPreset.Ansi75
            && template.Keys.Select((key, index) => key.Name == template.Binding(0, index)).All(identity => identity),
            "The default profile must use the complete ANSI 75% identity layout.");

        foreach (var (preset, count, width) in new[]
        {
            (LayoutPreset.Iso, 89, 18.5), (LayoutPreset.Abnt2_75, 86, 16.0), (LayoutPreset.Abnt2FullSize, 107, 23.0)
        })
        {
            var profile = Abnt2Profile(preset);
            var slots = CheckPreset(profile, preset, count, width, 6);
            var rows = PhysicalLayout.Arrange(profile.Keys, preset);
            var enter = slots["ret"].Key;
            Require(slots["ret"].Row == 2 && enter.Left == 13.5 && enter.Width == 1.5 &&
                enter.LowerInset == 0.25 && enter.Height == 2, $"{preset} ISO Enter geometry is incorrect.");
            Require(slots["bksl"].Key.Width == 1 && slots["lsft"].Key.Width == 1.25 && slots["rsft"].Key.Width == 1.75
                && slots["nubs"].Key.Width == 1 && slots["ro"].Key.Width == 1, $"{preset} ISO main block sizes are incorrect.");
            Require(rows[0].Keys.All(key => key.Height == 1) && rows[0].Keys.Select(key => key.KeyName).Take(13)
                .SequenceEqual(new[] { "esc" }.Concat(Enumerable.Range(1, 12).Select(n => $"f{n}"))), $"{preset} function row is incomplete.");
            Require(enter.Left + enter.Width == 15 && enter.Width - enter.LowerInset == 1.25 &&
                slots["rsft"].Key.Left == 13.25 && slots["rsft"].Key.Left + slots["rsft"].Key.Width == 15,
                $"{preset} Enter or Right Shift does not end at column 15.");
            if (preset == LayoutPreset.Abnt2FullSize)
            {
                Require(slots["kp+"].Key.Height == 1 && slots["kp."].Row == 3 && slots["kp,"].Row == 5 &&
                    slots["kp,"].Key.Left == 21 && slots["kprt"].Key.Height == 2 &&
                    new[] { "kp-", "kp+", "kp.", "kprt" }.All(name => slots[name].Key.Left == 22),
                    "The ABNT2 numpad must have four right-column keys and a bottom decimal comma.");
            }
            if (preset == LayoutPreset.Abnt2_75)
            {
                Require(new[] { "home", "pgup", "pgdn", "end" }.Select(name => slots[name].Row).SequenceEqual([1, 2, 3, 4]) &&
                    slots["up"].Key.Left == slots["down"].Key.Left && slots["up"].Key.Height == 0.5 &&
                    slots["down"].Key.Top == 0.5 && slots["left"].Key.Left == 13 && slots["rght"].Key.Left == 15,
                    "ABNT2 75% navigation or compact arrow geometry is incorrect.");
                Require(new[] { "ralt", "rmet", "rctl" }.All(name => slots[name].Key.Width == 1),
                    "ABNT2 75% right modifiers must be one unit wide.");
            }
            else
            {
                foreach (string name in new[] { "esc", "f1", "f4", "f5", "f8", "f9", "f12", "prnt", "slck", "pause", "ins", "up" })
                    Require(slots[name].Key.Left == desktop[name].Key.Left, $"{preset} displaced {name} from its TKL column.");
                for (int row = 1; row < 6; row++)
                {
                    var spans = rows[row].Keys.Where(key => key.Left < 15).Select(key => (key.Left, End: key.Left + key.Width)).ToList();
                    if (row == 3) spans.Add((enter.Left + enter.LowerInset, enter.Left + enter.Width));
                    var ordered = spans.OrderBy(span => span.Left).ToArray();
                    Require(ordered[0].Left == 0 && ordered[^1].End == 15 &&
                        ordered.Zip(ordered.Skip(1), (a, b) => a.End == b.Left).All(x => x),
                        $"{preset} main-block row {row} has a gap or overlap.");
                }
            }
        }

        CheckThinkPadAbnt();
        CheckSplit(compact);
        foreach (string key in new[] { "f2", "F11", "home", "pgup" })
            Require(PhysicalLayout.Infer(IdentityProfile(key).Keys) == LayoutPreset.Tenkeyless, $"Layout inference missed {key}.");
        foreach (string keys in new[] { "kp0 f2", "Numpad9" })
            Require(PhysicalLayout.Infer(IdentityProfile(keys).Keys) == LayoutPreset.FullSize, $"Layout inference missed {keys}.");
        Require(PhysicalLayout.Infer(IdentityProfile("nlck nubs").Keys) == LayoutPreset.Abnt2FullSize,
            "Layout inference missed an ABNT2 profile with a numpad.");
        Require(PhysicalLayout.Infer(IdentityProfile("nubs f2").Keys) == LayoutPreset.Iso, "Layout inference lost ISO detection.");
        Require(PhysicalLayout.Infer(compact.Keys) == LayoutPreset.Ansi60, "Layout inference missed the 61-key ANSI profile.");
        Console.WriteLine("ANSI, ABNT2, ThinkPad ABNT, and split preset geometry, source coverage, and layout inference passed.");
    }

    private static void CheckThinkPadAbnt()
    {
        var profile = IdentityProfile("""
            esc f1 f2 f3 f4 f5 f6 f7 f8 f9 f10 f11 f12 home end ins del
            grv 1 2 3 4 5 6 7 8 9 0 - = bspc
            tab q w e r t y u i o p [ ] ret
            caps a s d f g h j k l ; ' bksl
            lsft nubs z x c v b n m , . / rsft
            lctl lmet lalt spc ralt ro pgup up pgdn left down rght
            """);
        var slots = CheckPreset(profile, LayoutPreset.ThinkPadAbnt, 83, 15.09, 6);
        var rows = PhysicalLayout.Arrange(profile.Keys, LayoutPreset.ThinkPadAbnt);
        Require(rows.SelectMany(row => row.Keys).Where(key => key.Component == PhysicalComponent.Key)
            .Select(key => key.Index).SequenceEqual(Enumerable.Range(0, profile.Keys.Count)),
            "ThinkPad ABNT changed the physical source sequence.");
        var enter = slots["ret"].Key;
        Require(slots["ret"].Row == 2 && enter.Left == 13.5 && enter.LowerInset == 0.25 && enter.Height == 2 &&
            slots["rsft"].Key.Left == 12.25 && slots["rsft"].Key.Width == 2.75,
            "ThinkPad ABNT Enter or Right Shift geometry is incorrect.");
        Require(slots["ro"].Row == 5 && slots["ro"].Key.Legend == "/ ? °" &&
            slots["/"].Row == 4 && slots["/"].Key.Legend == "; :" && slots[";"].Key.Legend == "Ç",
            "ThinkPad ABNT lost the distinction between printed legends and source names.");
        var bottom = rows[5].Keys;
        Require(bottom[0].KeyName == "lctl" && bottom[1].Component == PhysicalComponent.Fn &&
            bottom[2].KeyName == "lmet" && bottom[7].Component == PhysicalComponent.FingerprintReader &&
            rows[3].Keys.Any(key => key.Component == PhysicalComponent.TrackPoint),
            "ThinkPad ABNT lost its bottom-row order or passive hardware.");
        foreach (var (upper, lower) in new[] { ("pgup", "left"), ("up", "down"), ("pgdn", "rght") })
            Require(Math.Abs(slots[upper].Key.Left - slots[lower].Key.Left) < 0.00001 &&
                slots[upper].Key.Height == 0.5 && slots[lower].Key.Top == 0.5,
                $"ThinkPad ABNT misaligned {upper} and {lower}.");
    }

    private static void CheckSplit(Keymap compact)
    {
        var rows = PhysicalLayout.Arrange(compact.Keys, LayoutPreset.Split);
        string[] expectedLeft = ["grv 1 2 3 4 5", "tab q w e r t", "caps a s d f g", "lsft z x c v b", "lctl lmet lalt spc"];
        string[] expectedRight = ["6 7 8 9 0 - = bspc", "y u i o p [ ] bksl", "h j k l ; ' ret", "n m , . / rsft", "spc ralt rmet menu rctl"];
        Require(rows.Count == 5, "The split preset must have five regular rows.");
        for (int row = 0; row < rows.Count; row++)
        {
            var keys = rows[row].Keys;
            foreach (var (part, names, start, end) in new[]
            {
                (keys.Where(key => key.Left < 7), expectedLeft[row], 0, 6),
                (keys.Where(key => key.Left >= 7), expectedRight[row], 7, 15)
            })
            {
                var half = part.ToArray();
                Require(string.Join(' ', half.Select(key => key.KeyName)) == names && half[0].Left == start &&
                    half[^1].Left + half[^1].Width == end &&
                    half.Zip(half.Skip(1)).All(pair => pair.First.Left + pair.First.Width == pair.Second.Left),
                    $"Split row {row} does not fill its {start}–{end} half.");
            }
        }
        var thumbs = rows[^1].Keys;
        foreach (string name in new[] { "spc" })
        {
            var copies = thumbs.Where(key => key.KeyName == name).ToArray();
            Require(copies.Length == 2 && copies[0].Width == 3 && copies[1].Width == 3 && copies[0].Index >= 0 && copies[0].Index == copies[1].Index,
                $"Split thumb copies of {name} do not share a source binding.");
        }
    }

    private static Keymap Without(Keymap document, string excluded)
    {
        var names = excluded.Split().ToHashSet();
        return IdentityProfile(string.Join(' ', document.Keys.Select(key => key.Name).Where(name => !names.Contains(name))));
    }

    private static Dictionary<string, (PlacedKey Key, int Row)> CheckPreset(Keymap document, LayoutPreset preset,
        int count, double width, int height)
    {
        var rows = PhysicalLayout.Arrange(document.Keys, preset);
        var placements = rows.SelectMany((group, row) => group.Keys.Where(key => key.Component == PhysicalComponent.Key)
            .Select(key => (Key: key, Row: row))).ToArray();
        Require(rows.Count == height && rows.All(row => !row.IsCustom) && placements.Length == count
            && Math.Abs(placements.Max(p => p.Key.Left + p.Key.Width) - width) < 0.00001,
            $"{preset} did not fit the expected physical layout.");
        var regions = placements.SelectMany(p => HitRegions(p.Key, p.Row)).ToArray();
        for (int i = 0; i < regions.Length; i++)
        {
            var region = regions[i];
            bool overlaps = regions.Take(i).Any(other => region.Top < other.Bottom && region.Bottom > other.Top &&
                region.Left < other.Right - 0.00001 && region.Right > other.Left + 0.00001);
            Require(!overlaps && region.Bottom <= rows.Count, $"{preset} misplaces {region.Name}.");
        }

        return placements.ToDictionary(p => p.Key.Index < 0 ? p.Key.KeyName : document.Keys[p.Key.Index].Name);
    }

    private static IEnumerable<(string Name, double Left, double Right, double Top, double Bottom)> HitRegions(PlacedKey key, int row)
    {
        double top = row + key.Top;
        double right = key.Left + key.Width;
        yield return (key.KeyName, key.Left, right, top, top + (key.LowerInset == 0 ? key.Height : 1));
        if (key.LowerInset > 0) yield return (key.KeyName, key.Left + key.LowerInset, right, top + 1, top + key.Height);
    }
}
