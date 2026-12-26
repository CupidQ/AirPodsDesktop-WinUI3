using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private BarLayout? _bar;

    private void UpdateTracks(double width)
    {
        var p = App.Options;
        bool volume = Studio.Catalog.Enabled("volume");
        var available = width - BottomBar.Padding.Left - BottomBar.Padding.Right;
        var plan = BarLayout.Fit(available, p, volume, Studio.Catalog.Enabled("mediaInfo"), _sleepAt.HasValue);
        // Identical rows can have different overflow contents when a module is disabled.
        MorePrevious.Visibility = MoreNext.Visibility = Show(!plan.Tracks && !p.HideTracks);
        MoreVolume.Visibility = Show(volume && !plan.Volume);
        MorePlaying.Visibility = Show(Studio.Catalog.Enabled("mediaInfo") && !plan.NowPlaying);
        MoreScan.Visibility = Show(!plan.Scan && !p.HideScan);
        ShowPlayer.Visibility = Show(Studio.Catalog.Enabled("player"));
        MoreCommands.Visibility = Show(Studio.Catalog.Enabled("commands"));
        MoreMiniFocus.Visibility = Show(Studio.Catalog.Enabled("focus"));
        MiniPickFocus.Visibility = MoreMiniFocus.Visibility;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(Transport,
            Studio.Catalog.Enabled("mediaInfo") ? "Ctrl+P 播放或暂停，右键或 Ctrl+I 查看正在播放" : "Ctrl+P 播放或暂停");
        // A disappearing tab stop should land on the menu that now contains its action.
        bool restoreFocus = (!plan.Tracks && (PreviousTrack.FocusState == FocusState.Keyboard ||
            NextTrack.FocusState == FocusState.Keyboard)) ||
            (!plan.Volume && VolumeButton.FocusState == FocusState.Keyboard) ||
            (!plan.Scan && ScanToggle.FocusState == FocusState.Keyboard) ||
            (!plan.NowPlaying && QuickPlaying.FocusState == FocusState.Keyboard);
        if (_bar == plan) return;
        _bar = plan;
        TransportGrid.ColumnDefinitions[2].Width = plan.Center ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        TransportGroup.Spacing = plan.Center ? 12 : 4;
        Transport.Width = Transport.Height = plan.Center ? 42 : 38;
        Transport.CornerRadius = new CornerRadius(plan.Center ? 21 : 19);
        PreviousTrack.Visibility = NextTrack.Visibility = Show(plan.Tracks);
        VolumeButton.Visibility = Show(plan.Volume);
        ScanToggle.Visibility = Show(plan.Scan);
        SleepStatus.Visibility = Show(plan.Sleep);
        StripDevice.Visibility = Show(plan.Name);
        StripIcon.Visibility = Show(plan.DeviceIcon);
        QuickPlaying.Visibility = Show(plan.NowPlaying);
        if (restoreFocus) MoreButton.Focus(FocusState.Keyboard);
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void ShowPlayer_Click(object sender, RoutedEventArgs e)
    {
        NowPlayingPanel.Hide();
        SelectPage("Player");
    }

    private void UpdateSleepControls()
    {
        SleepMenu.Text = _sleepAt is { } due ? $"定时停止播放   ·   {due:HH:mm}" : "定时停止播放";
        SleepStatus.Text = _sleepAt is { } at ? $"{at:HH:mm} 暂停" : "";
        CancelSleep.IsEnabled = _sleepAt.HasValue;
        UpdateTracks(RootGrid.ActualWidth);
    }

    private void Transport_RightTapped(object sender, Microsoft.UI.Xaml.Input.RightTappedRoutedEventArgs e)
    {
        if (!Studio.Catalog.Enabled("mediaInfo")) return;
        e.Handled = true;
        NowPlaying_Click(sender, new RoutedEventArgs());
    }
}
