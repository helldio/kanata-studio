using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace KanataStudio;

public class StudioDialog : Window
{
    public StudioDialog()
    {
        AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is Button { IsCancel: true }) Close(false);
        });
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None || OwnedWindows.Count > 0) return;
            e.Handled = true;
            Close(false);
        }, RoutingStrategies.Tunnel);
    }

    protected override Type StyleKeyOverride => typeof(Window);

    internal static Task<bool> ConfirmAsync(Window owner, string title, string message, string action)
    {
        var dialog = new StudioDialog
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 12 };
        dialog.Content = panel;
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        panel.Children.Add(buttons);
        var cancel = new Button { Content = "Cancel", IsCancel = true, IsDefault = true };
        buttons.Children.Add(cancel);
        dialog.Opened += (_, _) => cancel.Focus();
        EditorDialog.Command(buttons, action, () => dialog.Close(true));
        return dialog.ShowDialog<bool>(owner);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        var screen = Screens.ScreenFromWindow(this);
        if (screen != null)
        {
            MaxWidth = screen.WorkingArea.Width / screen.Scaling;
            MaxHeight = screen.WorkingArea.Height / screen.Scaling;
        }
    }
}

internal static class StudioTheme
{
    public static IBrush Brush(string name) =>
        (IBrush)Application.Current!.FindResource(name)!;
}

internal static class StudioFiles
{
    public static readonly FilePickerFileType Profile = new("Kanata profiles") { Patterns = ["*.kbd"] };

    public static async Task<string?> OpenAsync(Window owner, string title, params FilePickerFileType[] types)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = types.Length == 0 ? null : types
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public static async Task<string?> BrowseEngineAsync(Window owner, string title)
    {
        FilePickerFileType[] types = OperatingSystem.IsWindows()
            ? [new FilePickerFileType("Executables") { Patterns = ["*.exe"] }, FilePickerFileTypes.All]
            : [];
        return await OpenAsync(owner, title, types);
    }
}
