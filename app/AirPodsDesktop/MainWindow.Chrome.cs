using AirPodsDesktop.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private bool _customTitle;
    private void SyncChrome()
    {
        var custom = !App.Options.SystemTitle && AppWindowTitleBar.IsCustomizationSupported();
        if (custom == _customTitle) return;
        _customTitle = custom;
        ExtendsContentIntoTitleBar = custom;
        TitleBand.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        if (custom)
        {
            SetTitleBar(DragRegion);
            UpdateCaptionInsets();
        }
        else
        {
            SetTitleBar(null);
            AppWindow.TitleBar.ResetToDefault();
        }
    }

    private void UpdateCaptionInsets()
    {
        if (!_customTitle) return;
        var bar = AppWindow.TitleBar;
        var scale = RootGrid.XamlRoot?.RasterizationScale ?? 1;
        TitleBand.Padding = new Thickness(8 + bar.LeftInset / scale, 0, Math.Max(138, bar.RightInset / scale) + 4, 0);
    }
}
