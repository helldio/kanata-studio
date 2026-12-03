namespace KanataGui.Core;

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
        if (mode == WindowsAltGr) return this;
        if (ConfigEntry(AltGrDirective) is not { } entry)
            return AddConfigEntry($"{AltGrDirective} {mode}");
        if (mode != null) return Replace(entry.Value, mode);

        // Preserve comments and line breaks between the directive and its value.
        var spacing = Text.AsSpan(entry.Key.End, entry.Value.Start - entry.Key.End);
        return spacing.IndexOfAnyExcept(' ', '\t') < 0
            ? Parse(Text.Remove(entry.Key.Start, entry.Value.End - entry.Key.Start))
            : Parse(Text.Remove(entry.Value.Start, entry.Value.End - entry.Value.Start)
                .Remove(entry.Key.Start, entry.Key.End - entry.Key.Start));
    }
}
