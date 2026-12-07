using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace KanataStudio;

internal static class WindowEscape
{
    internal static void Attach(Window window, Action close)
    {
        // A newly opened modal can otherwise leave keyboard focus in its owner.
        // The window itself is a focus target when no child control has focus.
        window.Focusable = true;
        void EnsureWindowFocus()
        {
            if (window.OwnedWindows.Count > 0) return;
            if (window.FocusManager?.GetFocusedElement() is not Visual focused ||
                !ReferenceEquals(TopLevel.GetTopLevel(focused), window)) window.Focus();
        }
        window.Opened += (_, _) => EnsureWindowFocus();
        window.Activated += (_, _) => EnsureWindowFocus();
        window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None || window.OwnedWindows.Count > 0) return;
            e.Handled = true;
            close();
        }, RoutingStrategies.Tunnel);
    }
}
