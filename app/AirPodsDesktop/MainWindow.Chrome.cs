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
        else if (NavView.SelectedItem is NavigationViewItem item) WindowLabel.Text = "AirPods Desktop   /   " + item.Content;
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
    private void TitleFind_Click(object sender, RoutedEventArgs e) { NavView.IsPaneOpen = true; DispatcherQueue.TryEnqueue(() => Search.Focus(FocusState.Keyboard)); }
    private void TitleBattery_Click(object sender, RoutedEventArgs e) { ShowBatteryPopup(); }
    private void TitleCompact_Click(object sender, RoutedEventArgs e) { ToggleMini(); }

    private RectInt32? _previousBounds;
    private void ArrangeWindow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string layout } || AppWindow.Presenter is not OverlappedPresenter presenter) return;
        if (_restoreBounds.HasValue) ToggleMini();
        if (presenter.State == OverlappedPresenterState.Maximized) presenter.Restore();
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        _previousBounds = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
        var width = Math.Min(area.Width, AppWindow.Size.Width);
        var height = Math.Min(area.Height, AppWindow.Size.Height);
        var x = area.X + (area.Width - width) / 2;
        var y = area.Y + (area.Height - height) / 2;
        if (layout is "Left" or "Right")
        {
            width = area.Width / 2;
            height = area.Height;
            x = layout == "Left" ? area.X : area.X + area.Width - width;
            y = area.Y;
        }
        if (layout == "Sidebar")
        {
            width = Math.Min(area.Width, (int)(448 * RootGrid.XamlRoot.RasterizationScale));
            height = area.Height;
            x = area.X + area.Width - width;
            y = area.Y;
        }
        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private void UndoArrange_Click(object sender, RoutedEventArgs e)
    {
        if (_previousBounds is not { } last) return;
        if (_restoreBounds.HasValue) ToggleMini();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized } p) p.Restore();
        AppWindow.MoveAndResize(last);
        _previousBounds = null;
    }
}
