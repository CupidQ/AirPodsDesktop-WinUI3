using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private int? _material;
    private void ApplyAppearance()
    {
        var p = App.Options;
        if (_material != p.Material)
        {
            _material = p.Material;
            SystemBackdrop = p.Material switch
            {
                2 when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
                0 or 1 when MicaController.IsSupported() => new MicaBackdrop
                    { Kind = p.Material == 1 ? MicaKind.BaseAlt : MicaKind.Base },
                _ => null
            };
            RootGrid.Background = SystemBackdrop == null ? (Brush)Application.Current.Resources["PageBackgroundBrush"] : null;
        }
        NavView.PaneDisplayMode = p.Navigation switch
        {
            1 => NavigationViewPaneDisplayMode.LeftCompact, 2 => NavigationViewPaneDisplayMode.Top,
            3 => NavigationViewPaneDisplayMode.LeftMinimal, _ => NavigationViewPaneDisplayMode.Auto
        };
        NavView.OpenPaneLength = p.PaneSize switch { 1 => 190, 2 => 260, _ => 208 };
        BottomBar.Padding = p.BarDensity switch
        {
            1 => new Thickness(8, 2, 8, 2), 2 => new Thickness(16, 14, 16, 14), _ => new Thickness(12, 8, 12, 8)
        };
        UpdateTracks(RootGrid.ActualWidth);
        ScanToggle.Visibility = p.HideScan ? Visibility.Collapsed : Visibility.Visible;
        StripStatus.Visibility = p.StripDetail == 3 ? Visibility.Collapsed : Visibility.Visible;
        if (_stripInfo != null) UpdateTrayTooltip(_stripInfo, force: true);
        App.History.CaptureEvents = Studio.Catalog.Enabled("events");
        App.History.CaptureSignal = Studio.Catalog.Enabled("shortsignal");
        App.History.CaptureDuration = Studio.Catalog.Enabled("duration");
        // Apply more
    }

    private void UpdateTracks(double width)
    {
        PreviousTrack.Visibility = NextTrack.Visibility = width < 500 || App.Options.HideTracks
            ? Visibility.Collapsed : Visibility.Visible;
    }
}
