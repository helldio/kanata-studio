using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Xunit;

namespace KanataStudio.Screenshots;

public sealed class LayoutAuditorTests
{
    [AvaloniaFact]
    public void FindsClippingAndSiblingOverlapThroughTransforms()
    {
        var canvas = new Canvas { Width = 100, Height = 100, ClipToBounds = true };
        var key = new Button { Content = "first", Width = 60, Height = 40 };
        var radio = new RadioButton { Content = "second", Width = 65, Height = 40 };
        Canvas.SetLeft(radio, 45);
        canvas.Children.Add(key);
        canvas.Children.Add(radio);
        var window = new Window { Width = 240, Height = 200, Content = canvas };
        window.Show();
        try
        {
            var errors = LayoutAuditor.Inspect(window);
            Assert.Contains(errors, error => error.Contains("first' overlaps RadioButton 'second"));
            Assert.Contains(errors, error => error.Contains("second'") && error.Contains("exceeds Canvas"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void AcceptsReachableScrollContentAndRejectsOverflowOnDisabledAxis()
    {
        var canvas = new Canvas { Width = 200, Height = 300, HorizontalAlignment = HorizontalAlignment.Left };
        var button = new Button { Content = "reachable", Width = 65, Height = 40 };
        canvas.Children.Add(button);
        Canvas.SetTop(button, 250);
        var scroll = new ScrollViewer
        {
            Width = 140, Height = 120, Content = canvas,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var window = new Window { Width = 240, Height = 200, Content = scroll };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(LayoutAuditor.Inspect(window));
            Canvas.SetLeft(button, 100);
            Assert.Contains(LayoutAuditor.Inspect(window),
                error => error.Contains("reachable'") && error.Contains("exceeds ScrollContentPresenter"));
        }
        finally { window.Close(); }
    }
}
