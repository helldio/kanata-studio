namespace KanataStudio.Core;

public sealed partial class Keymap
{
    private const string AltGrDirective = "windows-altgr";
    public const string CancelLctlPress = "cancel-lctl-press";
    public const string AddLctlRelease = "add-lctl-release";

    public string? WindowsAltGr => ConfigValue(AltGrDirective)?.Read(Text).Trim('"');

    public Keymap SetWindowsAltGr(string? mode)
    {
        if (mode is not (null or CancelLctlPress or AddLctlRelease))
            throw new FormatException($"Invalid value for {AltGrDirective}: {mode}.");
        return mode == WindowsAltGr ? this : SetConfigOption(AltGrDirective, mode);
    }
}
