using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace KanataStudio;

internal sealed class AboutDialog : StudioDialog
{
    internal AboutDialog()
    {
        Title = "About Kanata Studio";
        Width = 360;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var assembly = typeof(AboutDialog).Assembly;
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
        using var icon = AssetLoader.Open(new Uri("avares://KanataStudio/Assets/KanataStudio.png"));
        var logo = new Bitmap(icon);
        Closed += (_, _) => logo.Dispose();

        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 12,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 14,
                    Children =
                    {
                        new Image { Source = logo, Width = 48, Height = 48, VerticalAlignment = VerticalAlignment.Center },
                        new StackPanel
                        {
                            VerticalAlignment = VerticalAlignment.Center,
                            Spacing = 3,
                            Children =
                            {
                                new TextBlock { Text = "Kanata Studio", FontSize = 21, FontWeight = FontWeight.SemiBold },
                                new TextBlock { Text = $"Version {version}", Classes = { "hint" }, TextWrapping = TextWrapping.Wrap }
                            }
                        }
                    }
                },
                new TextBlock { Text = "Created by helldio" },
                new Button { Content = "Close", IsDefault = true, IsCancel = true, HorizontalAlignment = HorizontalAlignment.Right }
            }
        };
    }
}
