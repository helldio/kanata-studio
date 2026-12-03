using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using KanataGui.Core;

namespace KanataGui;

internal sealed class NativeProfileDialog : StudioDialog
{
    public Keymap Document { get; private set; }

    public NativeProfileDialog(Keymap document)
    {
        Document = document;
        Title = "Native Kanata Profile";
        Width = 780;
        Height = 640;
        MinWidth = 480;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto"),
            Margin = new Thickness(20), RowSpacing = 10 };
        Content = layout;
        layout.Children.Add(new TextBlock
        {
            Text = "Edit the .kbd source for this profile. Save or Run checks it with Kanata.",
            TextWrapping = TextWrapping.Wrap
        });
        var source = new TextBox
        {
            Name = "NativeProfileSource", Text = document.Text, NewLine = document.Newline,
            AcceptsReturn = true, FontFamily = new FontFamily("monospace")
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(source, ScrollBarVisibility.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(source, ScrollBarVisibility.Auto);
        AutomationProperties.SetName(source, "Kanata profile source");
        Grid.SetRow(source, 1);
        layout.Children.Add(source);
        var error = new TextBlock { Foreground = StudioTheme.Brush("Danger"), TextWrapping = TextWrapping.Wrap };
        Grid.SetRow(error, 2);
        layout.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        Grid.SetRow(buttons, 3);
        layout.Children.Add(buttons);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true });
        EditorDialog.Command(buttons, "Use edits", () =>
        {
            try
            {
                if (source.Text != document.Text) Document = Keymap.Parse(source.Text ?? "");
                Close(true);
            }
            catch (FormatException ex) { error.Text = ex.Message; }
        });
    }
}
