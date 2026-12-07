using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using KanataStudio.Core;

namespace KanataStudio;

internal static class KeycapGeometry
{
    public static void Place(Control control, PlacedKey key, int row, double columnUnit, double rowUnit, double inset)
    {
        double fullWidth = key.Width * columnUnit;
        double fullHeight = key.Height * rowUnit;
        double lowerWidth = (key.Width - key.LowerInset) * columnUnit;
        double horizontalInset = Math.Min(inset, lowerWidth / 4);
        double verticalInset = Math.Min(inset, fullHeight / 4);
        double width = control.Width = fullWidth - 2 * horizontalInset;
        double height = control.Height = fullHeight - 2 * verticalInset;
        control.HorizontalAlignment = HorizontalAlignment.Left;
        control.VerticalAlignment = VerticalAlignment.Top;
        control.Margin = new Thickness(key.Left * columnUnit + horizontalInset, key.Top * rowUnit + verticalInset,
            horizontalInset, verticalInset);
        Grid.SetRow(control, row);
        Grid.SetRowSpan(control, key.RowSpan);
        if (key.LowerInset == 0 || control is not Button button) return;

        // Use the same polygon for painting and hit testing, so the backslash key owns the notch.
        double notch = key.LowerInset * columnUnit;
        double step = Math.Min(rowUnit, height - (fullHeight - rowUnit) / 2);
        var outline = StreamGeometry.Parse(FormattableString.Invariant($"M0 0 H{width} V{height} H{notch} V{step} H0 Z"));
        button.Clip = outline;
        var border = new Avalonia.Controls.Shapes.Path
        {
            Data = outline, StrokeThickness = 2, IsHitTestVisible = false, Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        border.Bind(Shape.StrokeProperty, button.GetObservable(TemplatedControl.BorderBrushProperty));
        var padding = button.Padding;
        var content = new ContentPresenter
        {
            Content = button.Content,
            Padding = new Thickness(notch + padding.Left, padding.Top, padding.Right, padding.Bottom)
        };
        button.Padding = new Thickness(0);
        button.BorderThickness = new Thickness(0);
        button.CornerRadius = new CornerRadius(0);
        button.Content = new Grid { Children = { border, content } };
    }
}
