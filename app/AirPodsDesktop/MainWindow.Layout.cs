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

    private (WindowRect Bounds, bool Maximized)? _previousLayout;
    private void ArrangeWindow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string layout } || AppWindow.Presenter is not OverlappedPresenter presenter) return;
        if (_restoreBounds.HasValue) ToggleMini();
        bool maximized = presenter.State == OverlappedPresenterState.Maximized;
        if (maximized) presenter.Restore();
        var before = CurrentBounds;
        var next = before.Arrange(WorkArea(CurrentScreen), layout, RootGrid.XamlRoot.RasterizationScale);
        if (next == before && !maximized) return;
        _previousLayout = (before, maximized);
        UndoLayout.IsEnabled = true;
        Place(next);
    }

    private void UndoArrange_Click(object sender, RoutedEventArgs e)
    {
        if (_previousLayout is not { } last || AppWindow.Presenter is not OverlappedPresenter presenter) return;
        if (_restoreBounds.HasValue) ToggleMini();
        if (presenter.State == OverlappedPresenterState.Maximized) presenter.Restore();
        RestoreBounds(last.Bounds);
        if (last.Maximized) presenter.Maximize();
        _previousLayout = null;
        UndoLayout.IsEnabled = false;
    }

    private string? _dockCorner;
    private WindowRect? _lastDocked;

    private void Dock_Click(object sender, RoutedEventArgs e)
    {
        if (!_restoreBounds.HasValue || sender is not MenuFlyoutItem { Tag: string corner }) return;
        _dockCorner = corner == "Center" ? null : corner;
        if (_dockCorner == null)
            Place(CurrentBounds.Arrange(WorkArea(CurrentScreen), "Center", RootGrid.XamlRoot.RasterizationScale));
        PositionMini();
    }

    private void PositionMini()
    {
        Place(CurrentBounds.Dock(WorkArea(CurrentScreen), _dockCorner, RootGrid.XamlRoot.RasterizationScale));
        _lastDocked = _dockCorner == null ? null : CurrentBounds;
    }

    private DisplayArea? NextDisplay()
    {
        try
        {
            var screens = PlatformView.Snapshot(DisplayArea.FindAll());
            if (screens.Length < 2) return null;
            Array.Sort(screens, (a, b) =>
            {
                var left = a.WorkArea;
                var right = b.WorkArea;
                int order = left.X.CompareTo(right.X);
                return order != 0 ? order : left.Y.CompareTo(right.Y);
            });
            var current = CurrentScreen.DisplayId;
            int index = Array.FindIndex(screens, x => x.DisplayId.Equals(current));
            return screens[(index + 1) % screens.Length];
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or
            InvalidCastException or ArgumentOutOfRangeException)
        {
            // A monitor may disappear between FindAll and the work area query.
            return null;
        }
    }

    private void LayoutMenu_Opening(object sender, object args)
    {
        NextScreen.Visibility = Show(NextDisplay() != null);
        if (MiniPanel != null) MiniNextScreen.Visibility = NextScreen.Visibility;
    }

    private void NextScreen_Click(object sender, RoutedEventArgs e)
    {
        if (NextDisplay() is not { } display) return;
        if (AppWindow.Presenter is not OverlappedPresenter presenter) return;
        var area = WorkArea(display);
        var scale = RootGrid.XamlRoot.RasterizationScale;
        bool maximized = presenter.State == OverlappedPresenterState.Maximized;
        if (maximized) presenter.Restore();
        var before = CurrentBounds;
        if (!_restoreBounds.HasValue)
        {
            _previousLayout = (before, maximized);
            UndoLayout.IsEnabled = true;
        }
        var target = before.Arrange(area, "Center", scale);
        if (_restoreBounds.HasValue) target = target.Dock(area, _dockCorner, scale);
        Place(target);
        if (_restoreBounds.HasValue)
        {
            _lastDocked = _dockCorner == null ? null : CurrentBounds;
            ScheduleMiniResize();
        }
        if (maximized) presenter.Maximize();
    }
}
