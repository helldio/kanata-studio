using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls;
using KanataGui.Core;

namespace KanataGui;

internal sealed class ProfileSettingsDialog : StudioDialog
{
    private sealed record AltGrOption(string Label, string? Value);

    public Keymap Document { get; private set; }

    public ProfileSettingsDialog(Keymap document)
    {
        Document = document;
        Title = "Profile Settings";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var panel = new StackPanel { Margin = new Thickness(20) };
        Content = panel;
        AltGrOption[] options =
        [
            new("Default / Disabled", null),
            new("Cancel LCtrl press (Recommended for remapping AltGr)", Keymap.CancelLctlPress),
            new("Add LCtrl release", Keymap.AddLctlRelease)
        ];
        var selector = new ComboBox
        {
            ItemsSource = options, DisplayMemberBinding = new Avalonia.Data.Binding(nameof(AltGrOption.Label)),
            SelectedItem = options.FirstOrDefault(option => option.Value == document.WindowsAltGr)
        };
        panel.Children.Add(new Label { Content = "Windows _AltGr Handling (windows-altgr)", Target = selector, Padding = new Thickness(0,0,0,6) });
        panel.Children.Add(selector);
        if (selector.SelectedItem == null)
            panel.Children.Add(new TextBlock { Text = $"Current value: {document.WindowsAltGr}", TextWrapping = TextWrapping.Wrap });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0,14,0,0) };
        panel.Children.Add(buttons);
        var apply = new Button { Content = "_Apply", IsDefault = true, IsEnabled = selector.SelectedItem != null };
        buttons.Children.Add(apply);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true });
        selector.SelectionChanged += (_, _) => apply.IsEnabled = selector.SelectedItem != null;
        apply.Click += (_, _) =>
        {
            if (selector.SelectedItem is not AltGrOption option) return;
            Document = document.SetWindowsAltGr(option.Value);
            Close(true);
        };
    }
}
