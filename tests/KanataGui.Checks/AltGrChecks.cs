using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KanataGui;
using KanataGui.Core;

namespace KanataGui.Checks;

internal static partial class Program
{
    private static async Task CheckAltGrFiles(string engine)
    {
        const string config = "(defcfg\r\n  process-unmapped-keys no\r\n  windows-altgr #| keep comment |# MODE ;; keep this too\r\n)\r\n";
        const string layout = "(include actions.kbd)\r\n(defsrc ralt lctl)\r\n(deflayer base @erase lctl)\r\n";
        var unset = Keymap.Parse(layout);
        Require(ReferenceEquals(unset, unset.SetWindowsAltGr(null)), "Disabling an absent setting changed the profile.");
        string folder = Directory.CreateTempSubdirectory("Kanata AltGr checks ").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "actions.kbd"), "(defalias erase bspc)");
            string path = Path.Combine(folder, "AltGr profile.kbd");
            foreach (string mode in new[] { Keymap.CancelLctlPress, Keymap.AddLctlRelease })
            {
                string source = config.Replace("MODE", mode) + layout;
                var document = Keymap.Parse(source);
                Require(document.WindowsAltGr == mode, $"Failed to read {mode}.");
                var quoted = Keymap.Parse(config.Replace("MODE", $"\"{mode}\"") + layout);
                Require(quoted.WindowsAltGr == mode && ReferenceEquals(quoted, quoted.SetWindowsAltGr(mode)),
                    "Applying the existing mode changed its quoted value.");
                Require(document.Assign(0, 1, "esc").Text == source.Replace("base @erase lctl", "base @erase esc"),
                    "A binding edit changed the AltGr directive.");
                string other = mode == Keymap.CancelLctlPress ? Keymap.AddLctlRelease : Keymap.CancelLctlPress;
                var switched = document.SetWindowsAltGr(other);
                Require(switched.WindowsAltGr == other && switched.Text == config.Replace("MODE", other) + layout,
                    "Changing the AltGr mode rewrote surrounding text.");
                var disabled = document.SetWindowsAltGr(null);
                Require(disabled.WindowsAltGr == null && disabled.Text == source.Replace("windows-altgr", "").Replace(mode, ""),
                    "Disabling AltGr handling changed comments or formatting.");

                var generated = (mode == Keymap.CancelLctlPress ? unset : disabled).SetWindowsAltGr(mode);
                Require(generated.Text.Contains($"windows-altgr {mode}"), $"Failed to generate {mode}.");
                ExpectParser(await ProfileFiles.ExportAsync(generated, path, engine, true), 0, $"AltGr {mode} with relative include");
                var reopened = ProfileFiles.Open(path);
                Require(reopened.WindowsAltGr == mode && reopened.Text == generated.Text, "AltGr setting did not survive export.");
                ExpectParser(await ProfileFiles.ExportAsync(disabled, path, engine, true), 0, $"AltGr default after removing {mode}");
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void CheckAltGrWindow(MainWindow window, string folder)
    {
        var initial = Keymap.Parse("(defsrc altgr)(deflayer base altgr)(deflayer nav _)");
        string path = Path.Combine(folder, "window AltGr profile.kbd");
        File.WriteAllText(path, initial.Text);
        window.ShowDocument(initial, path);

        void EditBinding(string action)
        {
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                var dialog = Application.Current.Windows.OfType<BindingDialog>().Single();
                ((TextBox)dialog.FindName("ActionBox")).Text = action;
                Children<Button>(dialog).Single(button => button.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Children<Button>((StackPanel)window.FindName("Keyboard")).Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        void ChangeSetting(int expected, int choice)
        {
            var gear = (Button)window.FindName("SettingsButton");
            gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(gear.ContextMenu.IsOpen, "The gear did not open the Settings menu.");
            var item = gear.ContextMenu.Items.OfType<MenuItem>().Single(entry => Equals(entry.Header, "Profile Settings…"));
            gear.ContextMenu.IsOpen = false;
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                var dialog = Application.Current.Windows.OfType<ProfileSettingsDialog>().Single();
                var selector = Children<ComboBox>(dialog).Single();
                Require(selector.Items.Count == 3 && selector.SelectedIndex == expected, "Settings did not show the saved AltGr mode.");
                selector.SelectedIndex = choice;
                Children<Button>(dialog).Single(button => button.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }

        Keymap Save()
        {
            ApplicationCommands.Save.Execute(null, window);
            PumpUntil(() => !window.Title.Contains('*'));
            return ProfileFiles.Open(path);
        }

        EditBinding("ralt");
        Require(Save().WindowsAltGr == null, "An identity binding enabled AltGr handling.");
        EditBinding("_");
        Require(Save().WindowsAltGr == null, "A transparent binding enabled AltGr handling.");
        EditBinding("bspc");
        Require(((TextBlock)window.FindName("Status")).Text.Contains("Enabled windows-altgr cancel-lctl-press"),
            "Remapping AltGr did not report the automatic setting.");
        Require(Save().WindowsAltGr == Keymap.CancelLctlPress, "Remapping AltGr did not enable the recommended mode.");

        ChangeSetting(expected: 1, choice: 2);
        EditBinding("(tap-hold 200 200 bspc (layer-while-held nav))");
        var saved = Save();
        Require(saved.WindowsAltGr == Keymap.AddLctlRelease && saved.Binding(0, 0).StartsWith("(tap-hold"),
            "A new AltGr assignment replaced the explicit setting.");
        window.ShowDocument(saved, path);
        ChangeSetting(expected: 2, choice: 0);
        Require(Save().WindowsAltGr == null, "The default Settings option did not remove the directive.");
        Console.WriteLine("AltGr remaps, settings selection, and Save passed in the WPF editor.");
    }
}
