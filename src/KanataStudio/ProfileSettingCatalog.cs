using KanataStudio.Core;

namespace KanataStudio;

internal sealed record ProfileSetting(string Group, string Key, string Label, string Help,
    (string Label, string? Value)[]? Choices = null, int? Minimum = null, string? Example = null)
{
    public override string ToString() => Label;
}

internal static class ProfileSettingCatalog
{
    private const string Keyboard = "Keyboard";
    private const string Layers = "Layers";
    private const string Timing = "Tap-hold and chords";
    private const string Sequences = "Sequences";
    private const string Macros = "Macros and commands";
    private const string Mouse = "Mouse";
    private const string Linux = "Linux";
    private const string Windows = "Windows";
    private const string Tray = "Windows tray";
    private const string Mac = "macOS";

    private static readonly (string, string?)[] Toggle = [("On", "yes"), ("Off", "no")];

    // The catalog follows the v1.12.0 parser. Save and Run validate against the selected binary.
    public static readonly ProfileSetting[] Settings =
    [
        new(Keyboard, "process-unmapped-keys", "Watch unlisted keys", "Include keys outside defsrc in sequences, chords, and hold decisions. Use a native value to exclude specific keys outside defsrc.", Toggle, Example: "(all-except f24)"),
        new(Keyboard, "block-unmapped-keys", "Block unlisted keys", "Suppress unlisted keys that Kanata processes.", Toggle),
        new(Keyboard, "allow-hardware-repeat", "Allow hardware key repeat", "Allow repeat events from the operating system for held keys.", Toggle),
        new(Layers, "delegate-to-first-layer", "Fall back to the first layer", "Use bindings from the first declared layer when a switched layer has a transparent key.", Toggle),
        new(Layers, "transparent-key-resolution", "Transparent key lookup", "Choose where Kanata looks when the current layer uses a transparent binding.",
            [("Base layer", "to-base-layer"), ("Layer stack", "layer-stack")]),
        new(Layers, "log-layer-changes", "Log layer changes", "Include layer activations in Kanata's process output.", Toggle),
        new(Layers, "override-release-on-activation", "Tap override output", "Press and immediately release the override output when it activates.", Toggle),
        new(Timing, "concurrent-tap-hold", "Allow overlapping tap-holds", "Evaluate multiple tap-hold decisions together. The defchordsv2 directive requires this option.", Toggle),
        new(Timing, "tap-hold-require-prior-idle", "Idle time before holds (ms)", "Treat a tap-hold as a tap when typing resumed within this interval.", Minimum: 0),
        new(Timing, "chords-v2-min-idle", "Chord idle time (ms)", "Set how much time must pass without key activity before chord detection resumes.", Minimum: 5),
        new(Timing, "rapid-event-delay", "Rapid event delay (ms)", "Pause between certain synthesized events so applications can receive them in order.", Minimum: 0),
        new(Sequences, "sequence-timeout", "Sequence timeout (ms)", "Wait this long for the next key before cancelling the sequence.", Minimum: 1),
        new(Sequences, "sequence-input-mode", "Show sequence input", "Choose how sequence keystrokes appear while Kanata looks for a match.",
            [("Hide input", "hidden-suppressed"), ("Type, then erase on a match", "visible-backspaced"), ("Type only if the sequence fails", "hidden-delay-type")]),
        new(Sequences, "sequence-always-on", "Keep sequence mode active", "Listen for sequences without pressing a sequence leader.", Toggle),
        new(Sequences, "sequence-backtrack-modcancel", "Backtrack modifiers in sequences", "Allow sequence matching to backtrack across modifier transitions.", Toggle),
        new(Macros, "dynamic-macro-max-presses", "Recorded macro key limit", "Limit the number of key presses Kanata keeps in a dynamic macro.", Minimum: 0),
        new(Macros, "dynamic-macro-replay-delay-behaviour", "Recorded macro timing", "Replay dynamic macros with fixed timing or the intervals captured during recording.",
            [("Fixed intervals", "constant"), ("Recorded intervals", "recorded")]),
        new(Macros, "alias-to-trigger-on-load", "Alias to run on profile load", "Run an alias at startup and when the configuration reloads. Enter its name without @.", Example: "activate-nav"),
        new(Macros, "danger-enable-cmd", "Allow external command actions", "Allow command actions when the installed Kanata binary includes command support.", Toggle),
        new(Mouse, "movemouse-inherit-accel-state", "Carry mouse acceleration", "Transfer acceleration between overlapping mouse movement actions.", Toggle),
        new(Mouse, "movemouse-smooth-diagonals", "Smooth diagonal mouse movement", "Combine horizontal and vertical movement into a single diagonal motion.", Toggle),
        new(Mouse, "mouse-movement-key", "Mouse movement trigger key", "Feed physical mouse movement into a key. Applies on Linux, macOS, and Windows builds using Interception.", Example: "f24"),
        new(Linux, "linux-dev", "Input device paths", "Use explicit evdev paths instead of auto-detection. Enter a list of quoted paths.", Example: "(\"/dev/input/event3\")"),
        new(Linux, "linux-dev-names-include", "Input device names to include", "Capture only devices with names in this list.", Example: "(\"My Keyboard\")"),
        new(Linux, "linux-dev-names-exclude", "Input device names to exclude", "Skip devices with names in this list.", Example: "(\"My Mouse\")"),
        new(Linux, "linux-continue-if-no-devs-found", "Wait for input devices", "Keep Kanata running when no matching input device is connected.", Toggle),
        new(Linux, "linux-device-detect-mode", "Auto-detect input devices", "Choose which devices Kanata looks for when explicit paths are absent.",
            [("Keyboards only", "keyboard-only"), ("Keyboards and keyboard-mouse devices", "keyboard-mice"), ("All compatible devices", "any")]),
        new(Linux, "linux-unicode-u-code", "Unicode entry key", "Choose the key Kanata sends with Ctrl+Shift to start Unicode input.", Example: "u"),
        new(Linux, "linux-unicode-termination", "Finish Unicode entry", "Choose the keys Kanata presses after entering a Unicode code point.",
            [("Enter", "enter"), ("Space", "space"), ("Enter then Space", "enter-space"), ("Space then Enter", "space-enter")]),
        new(Linux, "linux-x11-repeat-delay-rate", "X11 key repeat", "Enter the initial delay in milliseconds and repeats per second, separated by a comma.", Example: "200,25"),
        new(Linux, "linux-use-trackpoint-property", "Mark output as TrackPoint", "Set the pointing-stick property on the virtual output device.", Toggle),
        new(Linux, "linux-output-device-name", "Virtual device name", "Name the device Kanata creates. Use quotes for names with spaces.", Example: "\"Kanata keyboard\""),
        new(Linux, "linux-output-device-bus-type", "Virtual device bus", "Choose the bus type reported by the virtual input device.",
            [("USB", "USB"), ("I8042", "I8042"), ("Virtual", "virtual")]),
        new(Windows, "windows-altgr", "AltGr handling", "Choose how Kanata handles the extra Left Ctrl signal associated with AltGr.",
            [("Cancel LCtrl press", Keymap.CancelLctlPress), ("Add LCtrl release", Keymap.AddLctlRelease)]),
        new(Windows, "windows-sync-keystates", "Sync Windows key states", "Synchronize Kanata's key states with the operating system.", Toggle),
        new(Windows, "windows-interception-keyboard-hwids", "Keyboard hardware IDs to include", "Capture the listed keyboards when using the Interception driver.", Example: "(\"70, 0, 60, 0\")"),
        new(Windows, "windows-interception-keyboard-hwids-exclude", "Keyboard hardware IDs to exclude", "Skip the listed keyboards when using Interception. Use this instead of a keyboard include list.", Example: "(\"70, 0, 60, 0\")"),
        new(Windows, "windows-interception-mouse-hwids", "Mouse hardware IDs to include", "Capture the listed mice when using the Interception driver.", Example: "(\"70, 0, 60, 0\")"),
        new(Windows, "windows-interception-mouse-hwids-exclude", "Mouse hardware IDs to exclude", "Skip the listed mice when using Interception.", Example: "(\"70, 0, 60, 0\")"),
        new(Windows, "windows-interception-mouse-hwid", "Single mouse hardware ID", "Capture one mouse when using the Interception driver. The plural setting accepts a list.", Example: "\"70, 0, 60, 0\""),
        new(Tray, "tray-icon", "Tray icon file", "Use an icon file in the Kanata GUI build. A relative path starts in the profile folder.", Example: "\"icons/kanata.ico\""),
        new(Tray, "icon-match-layer-name", "Use layer-specific tray icons", "Use icons named for the active layer in the Kanata GUI build.", Toggle),
        new(Tray, "tooltip-layer-changes", "Show layer tooltips", "Show a tooltip when the active layer changes in the Kanata GUI build.", Toggle),
        new(Tray, "tooltip-show-blank", "Show tooltip without a layer icon", "Allow a layer tooltip when the Kanata GUI build has no matching icon.", Toggle),
        new(Tray, "tooltip-no-base", "Hide base layer tooltip", "Suppress layer tooltips when returning to the base layer.", Toggle),
        new(Tray, "tooltip-duration", "Tooltip duration (ms)", "Set how long layer tooltips remain visible in the Kanata GUI build.", Minimum: 0),
        new(Tray, "tooltip-size", "Tooltip icon size", "Enter width and height in pixels, separated by a comma.", Example: "24,24"),
        new(Tray, "notify-cfg-reload", "Notify on profile reload", "Show a notification when the Kanata GUI build reloads the profile.", Toggle),
        new(Tray, "notify-cfg-reload-silent", "Mute reload notifications", "Show profile reload notifications without a sound.", Toggle),
        new(Tray, "notify-error", "Notify on errors", "Show Kanata errors as notifications in the Kanata GUI build.", Toggle),
        new(Mac, "macos-dev-names-include", "Keyboard names to include", "Capture only matching keyboards on macOS.", Example: "(\"My Keyboard\")"),
        new(Mac, "macos-dev-names-exclude", "Keyboard names to exclude", "Skip matching keyboards on macOS.", Example: "(\"My Keyboard\")"),
        new(Mac, "macos-continue-if-no-devs-found", "Wait for keyboards", "Keep Kanata running on macOS when no matching keyboard is connected.", Toggle)
    ];
}
