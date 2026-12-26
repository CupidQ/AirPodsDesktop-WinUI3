using AirPodsDesktop.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private WindowRect CurrentBounds
    {
        get
        {
            var p = AppWindow.Position;
            var s = AppWindow.Size;
            return new(p.X, p.Y, s.Width, s.Height);
        }
    }

    private static WindowRect WorkArea(DisplayArea display)
    {
        var a = display.WorkArea;
        return new(a.X, a.Y, a.Width, a.Height);
    }

    private DisplayArea CurrentScreen => DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest);

    private static RectInt32 NativeBounds(WindowRect b) => new(b.X, b.Y, b.Width, b.Height);

    private void Place(WindowRect target)
    {
        if (target != CurrentBounds && target.Width > 0 && target.Height > 0)
            AppWindow.MoveAndResize(NativeBounds(target));
    }

    private void RestoreBounds(WindowRect saved)
    {
        var screen = DisplayArea.GetFromRect(NativeBounds(saved), DisplayAreaFallback.Nearest);
        Place(saved.Inside(WorkArea(screen)));
    }
}
