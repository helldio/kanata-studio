using KanataGui.Core;

namespace KanataGui.Checks;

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

    private static Keymap IdentityProfile(string source) =>
        Keymap.Parse($"(defcfg process-unmapped-keys no)\n(defsrc\n{source}\n)\n(deflayer base\n{source}\n)\n");

    private static void CheckPhysicalLayouts()
    {
        var compact = Keymap.Create();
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
        var added = compact.AddLayer("other").AddSourceKey("f1");
        Require(added.Keys[^1].Name == "f1" && added.Binding(0, added.Keys.Count - 1) == "_"
            && added.Binding(1, added.Keys.Count - 1) == "_", "Adding a source key did not extend all layers.");

        var isoRows = PhysicalLayout.Arrange(compact.Keys, LayoutPreset.Iso);
        Require(isoRows.Count == 6 && isoRows[0].Keys.Select(key => key.KeyName).Take(13)
            .SequenceEqual(new[] { "esc" }.Concat(Enumerable.Range(1, 12).Select(n => $"f{n}"))), "ISO function row is incomplete.");
        var enter = isoRows[2].Keys.Single(key => key.IsIsoEnter);
        Require(enter.Left == 13.5 && enter.Width == 1.5 && enter.RowSpan == 2, "ISO Enter geometry is incorrect.");
        Require(isoRows[4].Keys.Any(key => key.KeyName == "nubs") && isoRows[4].Keys.Any(key => key.KeyName == "ro"),
            "ISO extra keys are missing.");
        for (int row = 1; row < 6; row++)
        {
            var spans = isoRows[row].Keys.Select(key => (key.Left, End: key.Left + key.Width)).ToList();
            if (row == 3) spans.Add((enter.Left, enter.Left + enter.Width));
            var ordered = spans.OrderBy(span => span.Left).ToArray();
            Require(ordered[0].Left == 0 && ordered[^1].End == 15 &&
                ordered.Zip(ordered.Skip(1), (a, b) => a.End == b.Left).All(x => x), $"ISO row {row} has a gap or overlap.");
        }

        foreach (string key in new[] { "f2", "F11", "home", "pgup" })
            Require(PhysicalLayout.Infer(IdentityProfile(key).Keys) == LayoutPreset.Tenkeyless, $"Layout inference missed {key}.");
        foreach (string keys in new[] { "kp0 f2", "nlck nubs", "Numpad9" })
            Require(PhysicalLayout.Infer(IdentityProfile(keys).Keys) == LayoutPreset.FullSize, $"Layout inference missed {keys}.");
        Require(PhysicalLayout.Infer(IdentityProfile("nubs f2").Keys) == LayoutPreset.Iso, "Layout inference lost ISO detection.");
        Require(PhysicalLayout.Infer(compact.Keys) == LayoutPreset.Ansi60, "The default profile no longer uses the 60% view.");
        Console.WriteLine("ANSI preset geometry, source coverage, and layout inference passed.");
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
        var placements = rows.SelectMany((group, row) => group.Keys.Select(key => (Key: key, Row: row))).ToArray();
        Require(rows.Count == height && rows.All(row => !row.IsCustom) && placements.Length == count
            && placements.Max(p => p.Key.Left + p.Key.Width) == width, $"{preset} did not fit the expected physical layout.");
        foreach (var (key, row) in placements)
        {
            bool overlaps = placements.Any(other => !ReferenceEquals(other.Key, key)
                && row < other.Row + other.Key.RowSpan && row + key.RowSpan > other.Row
                && key.Left < other.Key.Left + other.Key.Width && key.Left + key.Width > other.Key.Left);
            Require(!overlaps && row + key.RowSpan <= rows.Count, $"{preset} misplaces {key.KeyName}.");
        }

        return placements.ToDictionary(p => p.Key.Index < 0 ? p.Key.KeyName : document.Keys[p.Key.Index].Name);
    }
}
