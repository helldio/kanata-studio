namespace KanataStudio.Core;

public static class KeyCatalog
{
    public static readonly (string Name, string Label, string Prefix)[] Modifiers =
    [
        ("lctl", "LCtrl", "C-"), ("rctl", "RCtrl", "RC-"), ("lsft", "LShift", "S-"),
        ("rsft", "RShift", "RS-"), ("lalt", "LAlt", "A-"), ("ralt", "RAlt / AltGr", "RA-"),
        ("lmet", "LWin / Super", "M-"), ("rmet", "RWin", "RM-")
    ];

    public static (string Key, string[] Modifiers) SplitShortcut(string shortcut)
    {
        var modifiers = new List<string>();
        while (true)
        {
            if (shortcut.StartsWith("AG-", StringComparison.Ordinal)) shortcut = "RA-" + shortcut[3..];
            var match = Modifiers.FirstOrDefault(m => shortcut.StartsWith(m.Prefix, StringComparison.Ordinal));
            if (match.Name == null) break;
            modifiers.Add(match.Name);
            shortcut = shortcut[match.Prefix.Length..];
        }
        return (shortcut, modifiers.ToArray());
    }

    public static string KeyLabel(string key) => key switch
    {
        "bspc" => "Backspace", "ret" => "Enter", "spc" => "Space", "esc" => "Escape",
        "ins" => "Insert", "del" => "Delete", "pgup" => "Page Up", "pgdn" => "Page Down", "rght" => "Right",
        "volu" => "Volume up", "vold" => "Volume down", "pp" => "Play / pause", "next" => "Next track", "prev" => "Previous track",
        "mlft" => "Left mouse", "mrgt" => "Right mouse", "mmid" => "Middle mouse", "mfwd" => "Mouse forward", "mbck" => "Mouse back",
        "caps" => "Caps Lock", "nlck" => "Num Lock", "slck" => "Scroll Lock", "prnt" => "Print Screen",
        "grv" => "Grave", "bksl" => "Backslash", _ => Modifiers.FirstOrDefault(m => m.Name == key).Label ?? key
    };
}
