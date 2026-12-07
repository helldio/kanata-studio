using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using KanataStudio.Core;

namespace KanataStudio.Checks;

internal static partial class Program
{
    private static async Task CheckProfileSettingsFiles(string engine)
    {
        const string text = "\uFEFF;; settings fixture\r\n(defcfg\r\n  process-unmapped-keys #| keep |# \"true\"\r\n  sequence-timeout 500 ;; keep timeout comment\r\n)\r\n" +
            "(defsrc a b f24)\r\n(deflayer base a b f24)\r\n";
        var original = Keymap.Parse(text);
        var custom = original.SetConfigOption("process-unmapped-keys", "(all-except f23)");
        var timed = custom.SetConfigOption("sequence-timeout", "750");
        Require(timed.Text == text.Replace("\"true\"", "(all-except f23)").Replace("500", "750"),
            "Editing configuration options changed other spans.");
        Require(ReferenceEquals(timed, timed.SetConfigOption("sequence-timeout", "750")), "An unchanged setting rewrote the source.");
        Require(timed.SetConfigOption("process-unmapped-keys", null).Text ==
            timed.Text.Replace("process-unmapped-keys", "").Replace("(all-except f23)", ""), "Reset removed a comment.");
        Require(ReferenceEquals(timed, timed.SetConfigOption("missing-option", null)), "Reset changed an absent setting.");
        ExpectFormat(() => timed.SetConfigOption("sequence-timeout", "750 another-option"), "multiple configuration values");
        var portable = timed.SetConfigOption("sequence-input-mode", "hidden-delay-type")
            .SetConfigOption("transparent-key-resolution", "layer-stack")
            .SetConfigOption("rapid-event-delay", "0")
            .SetConfigOption("linux-output-device-name", "\"Studio keyboard\"")
            .SetConfigOption("linux-x11-repeat-delay-rate", "200,25")
            .SetConfigOption("tooltip-size", "24,24");
        Require(portable.ConfigOptions()["linux-output-device-name"] == "\"Studio keyboard\"" &&
            !portable.Text.Replace("\r\n", "").Contains('\n'), "Added options lost their value or CRLF.");
        var noSettings = Keymap.Parse("(defsrc a)(deflayer base a)");
        Require(noSettings.SetConfigOption("log-layer-changes", "yes").ConfigOptions()["log-layer-changes"] == "yes",
            "A profile without defcfg did not receive its first option.");

        string folder = Directory.CreateTempSubdirectory("Studio profile settings ").FullName;
        try
        {
            string path = Path.Combine(folder, "settings profile.kbd");
            ExpectParser(await ProfileFiles.ExportAsync(portable, path, engine, false), 0, "typed and native profile settings");
            Require(ProfileFiles.Open(path).Text == portable.Text, "Saved settings did not round-trip.");
            ExpectParser(await ProfileFiles.ExportAsync(portable.SetConfigOption("sequence-input-mode", "unknown-mode"),
                path, engine, true), 1, "unsupported setting value");
            Require(ProfileFiles.Open(path).Text == portable.Text, "Rejected settings replaced the valid profile.");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static ProfileSettingsDialog OpenProfileSettings(MainWindow window)
    {
        var settings = window.FindControl<Button>("SettingsButton")!;
        Click(settings);
        Require(settings.ContextMenu!.IsOpen, "The Settings menu did not open.");
        var item = settings.ContextMenu.Items.OfType<MenuItem>().Single(entry => Equals(entry.Header, "Profile Settings\u2026"));
        settings.ContextMenu.Close();
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        return window.OwnedWindows.OfType<ProfileSettingsDialog>().Single();
    }

    private static void SelectSetting(ProfileSettingsDialog dialog, string key)
    {
        var search = Children<TextBox>(dialog).Single(box => box.Name == "SearchSettings");
        search.Text = key;
        Dispatcher.UIThread.RunJobs();
        var list = Children<ListBox>(dialog).Single();
        var item = list.Items.OfType<ProfileSetting>().Single(setting => setting.Key == key);
        list.SelectedItem = item;
    }

    private static void CheckProfileSettingsWindow(MainWindow window, string folder)
    {
        var initial = Keymap.Parse(";; keep comment\r\n(defcfg log-layer-changes \"TRUE\")\r\n(defsrc a b)\r\n(deflayer base a b)\r\n");
        string path = Path.Combine(folder, "profile settings.kbd");
        File.WriteAllText(path, initial.Text);
        window.ShowDocument(initial, path);
        var dialog = OpenProfileSettings(window);
        Children<TextBox>(dialog).Single(box => box.Name == "SearchSettings").Text = "windows altgr";
        Dispatcher.UIThread.RunJobs();
        Require(Children<ListBox>(dialog).Single().Items.OfType<ProfileSetting>().Single().Key == "windows-altgr",
            "Search did not match terms across the category and setting label.");
        SelectSetting(dialog, "log-layer-changes");
        var selector = Children<ComboBox>(dialog).Single(box => box.Name == "SettingChoices");
        Require(selector.SelectedIndex == 1, "A native true value did not select On.");
        selector.SelectedIndex = 2;
        Click(Children<Button>(dialog).Single(button => button.IsCancel));
        Require(!window.Title!.Contains('*'), "Cancel applied a settings draft.");

        dialog = OpenProfileSettings(window);
        SelectSetting(dialog, "sequence-timeout");
        var timeout = Children<TextBox>(dialog).Single(box => box.Name == "SettingValue");
        timeout.Text = "0";
        Dispatcher.UIThread.RunJobs();
        var apply = Children<Button>(dialog).Single(button => button.IsDefault);
        Click(apply);
        Require(window.OwnedWindows.Contains(dialog) && Children<TextBlock>(dialog).Any(
            text => text.Text?.Contains("1 to 65535") == true), "An invalid timeout did not keep Settings open with a diagnostic.");
        timeout.Text = "750";
        Dispatcher.UIThread.RunJobs();

        SelectSetting(dialog, "process-unmapped-keys");
        Children<ComboBox>(dialog).Single(box => box.Name == "SettingChoices").SelectedIndex = 3;
        Children<TextBox>(dialog).Single(box => box.Name == "SettingValue").Text = "(all-except f23)";
        Dispatcher.UIThread.RunJobs();
        Click(Children<Button>(dialog).Single(button => button.Name == "EditProfileSource"));
        var sourceDialog = dialog.OwnedWindows.OfType<NativeProfileDialog>().Single();
        var source = Children<TextBox>(sourceDialog).Single();
        var draft = Keymap.Parse(source.Text!);
        Require(draft.ConfigOptions()["sequence-timeout"] == "750" &&
            draft.ConfigOptions()["process-unmapped-keys"] == "(all-except f23)", "Native source omitted the draft settings.");
        source.Text = draft.Text.Replace("(defsrc a b)", "(defsrc a b f24)")
            .Replace("(deflayer base a b)", "(deflayer base a b f24)")
            + "(defvirtualkeys flash esc)\r\n";
        Click(Children<Button>(sourceDialog).Single(button => Equals(button.Content, "Use edits")));
        PumpUntil(() => !dialog.OwnedWindows.Contains(sourceDialog));
        Require(window.OwnedWindows.Contains(dialog) && !window.Title!.Contains('*'), "Native edits escaped the settings draft.");
        Click(apply);
        Require(window.Title!.Contains('*') &&
            Children<Button>(window.FindControl<Grid>("Keyboard")!).Count(button => button.Tag is int index && index >= 0) == 3,
            "Applying source edits did not refresh the keyboard.");
        Click(window.FindControl<Button>("SaveButton")!);
        PumpUntil(() => !window.Title!.Contains('*'));
        var saved = ProfileFiles.Open(path);
        Require(saved.Text.StartsWith(";; keep comment\r\n") &&
            saved.ConfigOptions()["log-layer-changes"] == "\"TRUE\"" &&
            saved.ConfigOptions()["sequence-timeout"] == "750" &&
            saved.Text.Contains("(defvirtualkeys flash esc)"), "Save changed untouched settings or lost the draft.");
        File.WriteAllText(Path.Combine(folder, "source-include.kbd"), "(defalias included C-c)");
        var original = Keymap.Parse(";; preserve this comment\r\n#| raw block |#\r\n(include source-include.kbd)\r\n(defsrc a)\r\n(deflayer base @included)\r\n");
        window.ShowDocument(original, path);
        Click(window.FindControl<Button>("SourceButton")!);
        var direct = window.OwnedWindows.OfType<NativeProfileDialog>().Single();
        var raw = Children<TextBox>(direct).Single(box => box.Name == "NativeProfileSource");
        var message = Children<TextBlock>(direct).Single(block => block.Name == "SourceDiagnostics");
        raw.Text = original.Text.Replace("@included)", "not-a-kanata-action)");
        Click(Children<Button>(direct).Single(button => button.Name == "ApplySource"));
        PumpUntil(() => message.Text?.Contains("Unknown key/action") == true);
        Require(window.OwnedWindows.Contains(direct) && !window.Title!.Contains('*'),
            "Invalid source was applied or the parser diagnostic was lost.");
        raw.Text = original.Text.Replace("(deflayer base @included)", "(deflayer base a)");
        string expected = raw.Text;
        Click(Children<Button>(direct).Single(button => button.Name == "ApplySource"));
        PumpUntil(() => !window.OwnedWindows.Contains(direct));
        Require(window.Title!.Contains('*') && direct.Document.Text == expected && direct.Document.Text.Contains("#| raw block |#"),
            "Validated source did not preserve comments or apply the edit.");
        Require(!Directory.EnumerateFiles(folder, ".kanata-source-*.kbd").Any(), "Source validation left a temporary profile.");
        Console.WriteLine("Settings search, validation, cancellation, native source, and Save passed.");
    }
}
