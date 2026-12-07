using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using Xunit;

namespace KanataStudio.Screenshots;

internal static class LayoutAuditor
{
    private const double Tolerance = 0.75;
    private const double OverlapTolerance = 0.01;

    public static void AssertFits(Window window, string screen)
    {
        var errors = Inspect(window);
        Assert.True(errors.Count == 0, $"{screen} ({window.ClientSize})\n{string.Join("\n", errors)}");
    }

    internal static IReadOnlyList<string> Inspect(Window window)
    {
        window.UpdateLayout();
        var errors = new List<string>();
        Visit(window, [window]);
        return errors;

        void Visit(Visual parent, IReadOnlyList<Visual> clips)
        {
            var children = parent.GetVisualChildren().Where(child => child.IsEffectivelyVisible).ToArray();
            var buttons = children.OfType<Button>().Select(button => (button, rect: BoundsIn(button, parent))).ToArray();
            for (int i = 0; i < buttons.Length; i++)
                for (int j = i + 1; j < buttons.Length; j++)
                {
                    var overlap = buttons[i].rect.Intersect(buttons[j].rect);
                    if (overlap.Width <= OverlapTolerance || overlap.Height <= OverlapTolerance) continue;
                    // An ISO Enter has a rectangular layout slot and an L-shaped hit region.
                    if (buttons[i].button.Clip != null || buttons[j].button.Clip != null)
                    {
                        overlap = new CombinedGeometry(GeometryCombineMode.Intersect,
                            HitGeometry(buttons[i].button, parent), HitGeometry(buttons[j].button, parent)).Bounds;
                    }
                    if (overlap.Width > OverlapTolerance && overlap.Height > OverlapTolerance)
                        errors.Add($"{Describe(buttons[i].button)} overlaps {Describe(buttons[j].button)} by {overlap.Size}.");
                }

            foreach (var child in children)
            {
                if (child is Button or TextBox or SelectingItemsControl or ListBoxItem or ScrollBar or Slider)
                {
                    // Scrollbar page regions have zero size when the thumb is at the end of the track.
                    if (child is not RepeatButton && (child.Bounds.Width <= 0 || child.Bounds.Height <= 0))
                        errors.Add($"{Describe(child)} has no drawable bounds.");
                    foreach (var clip in clips)
                    {
                        Rect rect = BoundsIn(child, clip);
                        Rect limit = clip switch
                        {
                            Window root => new Rect(root.ClientSize),
                            ScrollContentPresenter scroll => ReachableViewport(scroll, rect),
                            _ => new Rect(clip.Bounds.Size)
                        };
                        if (clip.Clip is { } geometry) limit = limit.Intersect(geometry.Bounds);

                        // Outer clips see the portion that can currently be painted by nested scroll viewports.
                        foreach (var viewport in clips.SkipWhile(item => item != clip).Skip(1).OfType<ScrollContentPresenter>())
                            rect = rect.Intersect(BoundsIn(viewport, clip));

                        if (rect.Width > 0 && rect.Height > 0 && !limit.Inflate(Tolerance).Contains(rect))
                            errors.Add($"{Describe(child)} at {rect} exceeds {Describe(clip)} at {limit}.");
                    }
                }
                Visit(child, child.ClipToBounds || child.Clip != null || child is ScrollContentPresenter
                    ? [.. clips, child] : clips);
            }
        }
    }

    private static Rect ReachableViewport(ScrollContentPresenter scroll, Rect control)
    {
        var offset = scroll.Offset;
        var extent = scroll.Extent;
        var viewport = scroll.Bounds.Size;
        // A control may be offscreen along a scrollable axis when scrolling can expose its full bounds.
        bool horizontal = scroll.CanHorizontallyScroll && control.Width <= viewport.Width + Tolerance;
        bool vertical = scroll.CanVerticallyScroll && control.Height <= viewport.Height + Tolerance;
        return new Rect(horizontal ? -offset.X : 0, vertical ? -offset.Y : 0,
            horizontal ? Math.Max(extent.Width, viewport.Width) : viewport.Width,
            vertical ? Math.Max(extent.Height, viewport.Height) : viewport.Height);
    }

    internal static Rect BoundsIn(Visual child, Visual ancestor) =>
        new Rect(child.Bounds.Size).TransformToAABB(child.TransformToVisual(ancestor)
            ?? throw new InvalidOperationException("The visual has no transform to its ancestor."));

    private static Geometry HitGeometry(Button button, Visual parent) => button.Clip is { } clip
        ? new CombinedGeometry(GeometryCombineMode.Intersect, new RectangleGeometry(new Rect(button.Bounds.Size)), clip)
            { Transform = new MatrixTransform(button.TransformToVisual(parent)!.Value) }
        : new RectangleGeometry(BoundsIn(button, parent));

    private static string Describe(Visual visual) =>
        $"{visual.GetType().Name} '{visual.Name ?? AutomationProperties.GetName(visual) ??
            (visual as ContentControl)?.Content?.ToString() ?? (visual as Control)?.TemplatedParent?.GetType().Name ?? ""}'";
}
