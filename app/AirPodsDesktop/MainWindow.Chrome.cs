using AirPodsDesktop.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private bool _customTitle;
    private void SyncChrome()
    {
        var custom = !App.Options.SystemTitle && AppWindowTitleBar.IsCustomizationSupported();
        if (custom == _customTitle) return;
        _customTitle = custom;
        NavView.IsBackButtonVisible = custom ? NavigationViewBackButtonVisible.Collapsed : NavigationViewBackButtonVisible.Visible;
        ExtendsContentIntoTitleBar = custom;
        TitleBand.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
        if (custom)
        {
            SetTitleBar(DragRegion);
            UpdateCaptionInsets();
            UpdateTitleColors();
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
        if (_restoreBounds != null) WindowLabel.Text = "AirPods Desktop";
        else if (NavView.SelectedItem is NavigationViewItem item)
            WindowLabel.Text = "AirPods Desktop   /   " + PageName(item);
        var width = RootGrid.ActualWidth;
        TitleActions.Visibility = width >= 520 && _restoreBounds == null && !App.Options.PlainTitle ? Visibility.Visible : Visibility.Collapsed;
        TitleNavigation.Visibility = width >= 410 && _restoreBounds == null ? Visibility.Visible : Visibility.Collapsed;
        TitleFind.Visibility = width >= 610 ? Visibility.Visible : Visibility.Collapsed;
        TitleBattery.Visibility = width >= 560 ? Visibility.Visible : Visibility.Collapsed;
        var bar = AppWindow.TitleBar;
        var scale = RootGrid.XamlRoot?.RasterizationScale ?? 1;
        TitleBand.Padding = new Thickness(8 + bar.LeftInset / scale, 0, Math.Max(138, bar.RightInset / scale) + 4, 0);
    }

    private void UpdateTitleColors()
    {
        if (!_customTitle) return;
        var bar = AppWindow.TitleBar;
        if (MotionFx.HighContrast)
        {
            bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = null;
            bar.ButtonForegroundColor = bar.ButtonInactiveForegroundColor = null;
            return;
        }
        bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        bar.ButtonForegroundColor = RootGrid.ActualTheme == ElementTheme.Dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        bar.ButtonInactiveForegroundColor = RootGrid.ActualTheme == ElementTheme.Dark
            ? Windows.UI.Color.FromArgb(184, 255, 255, 255) : Windows.UI.Color.FromArgb(184, 0, 0, 0);
    }

    private void TitleBack_Click(object sender, RoutedEventArgs e) => GoBack();
    private void UpdateHistoryButtons()
    {
        NavView.IsBackEnabled = TitleBack.IsEnabled = ContentFrame.CanGoBack;
        TitleForward.IsEnabled = ContentFrame.CanGoForward;
    }

    private void TitleForward_Click(object sender, RoutedEventArgs e) => GoForward();
    private void GoForward()
    {
        if (!ContentFrame.CanGoForward) return;
        // Forward reuses the transition on its original PageStackEntry.
        ContentFrame.GoForward();
        SelectPage(ContentFrame.CurrentSourcePageType.Name.Replace("Page", ""));
    }

    private void PruneHistory()
    {
        foreach (var stack in new[] { ContentFrame.BackStack, ContentFrame.ForwardStack })
        {
            for (int i = stack.Count - 1; i >= 0; i--)
            {
                var type = stack[i].SourcePageType;
                if ((type == typeof(Views.PlayerPage) && !Studio.Catalog.Enabled("player")) ||
                    (type == typeof(Views.FocusPage) && !Studio.Catalog.Enabled("focus")))
                    stack.RemoveAt(i);
            }
        }
        UpdateHistoryButtons();
    }
    private void TitleFind_Click(object sender, RoutedEventArgs e) => FocusSearch();
    private void TitleBattery_Click(object sender, RoutedEventArgs e) { ShowBatteryPopup(); }
    private void TitleCompact_Click(object sender, RoutedEventArgs e) { ToggleMini(); }
}
