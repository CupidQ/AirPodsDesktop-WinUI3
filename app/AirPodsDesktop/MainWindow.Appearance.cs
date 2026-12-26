using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private (bool, bool, bool, bool) _motionLimits;
    private int? _material;
    private void ApplyAppearance()
    {
        if (!App.Options.RetryScanning) CancelRetry();
        UpdateSettingsIssue();
        var p = App.Options;
        var limits = (!Studio.Catalog.Enabled("motion") || p.Motion == 2, p.Travel == 2, p.FadeLevel == 2, p.NoPulse);
        if (limits != _motionLimits)
        {
            Services.MotionFx.Finish();
            _motionLimits = limits;
        }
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
        if (RootGrid.IsLoaded) UpdatePlaybackObserver();
        if (!Studio.Catalog.Enabled("mediaInfo") && _mediaClock.IsEnabled) NowPlayingPanel.Hide();
        PlayerNav.Visibility = Studio.Catalog.Enabled("player") ? Visibility.Visible : Visibility.Collapsed;
        FocusNav.Visibility = Studio.Catalog.Enabled("focus") ? Visibility.Visible : Visibility.Collapsed;
        if (!Studio.Catalog.Enabled("focus") && App.Timer.Active) App.Timer.Stop();
        App.Timer.Record(Studio.Catalog.Enabled("focus") && Studio.Catalog.Enabled("journal"));
        SyncChrome();
        UpdateCaptionInsets();
        PruneHistory();
        MuteNotices.IsEnabled = Studio.Catalog.Enabled("notices");
        if (!Studio.Catalog.Enabled("notices"))
        {
            _alerts.Reset();
            ClearNotices();
        }
        else
        {
            if (!p.FullAlert)
            {
                _alerts.StopCharging();
                CancelNotice(Services.NoticeKind.Charge);
            }
            if (!p.LostAlert) CancelNotice(Services.NoticeKind.Lost);
            if (!p.BreakReminder) CancelNotice(Services.NoticeKind.Break);
            if (!Studio.Catalog.Enabled("focus")) CancelNotice(Services.NoticeKind.Focus);
        }
        if (!Studio.Catalog.Enabled("commands")) _recentCommands.Clear();
        VolumeButton.Visibility = Studio.Catalog.Enabled("volume") ? Visibility.Visible : Visibility.Collapsed;
        MiniVolume.Visibility = VolumeButton.Visibility;
        // Apply more
    }

    private void UpdateTracks(double width)
    {
        PreviousTrack.Visibility = NextTrack.Visibility = width < 500 || App.Options.HideTracks
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool _following;
    private void UpdatePlaybackObserver()
    {
        var enabled = Studio.Catalog.Enabled("indicator");
        if (enabled == _following) return;
        _following = enabled;
        if (!enabled)
        {
            App.Playback.StopListening();
            TransportGlyph.Glyph = "\uE768";
            ToolTipService.SetToolTip(Transport, "播放或暂停");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Transport, "播放或暂停");
            return;
        }
        App.Playback.Listen(DispatcherQueue, playing =>
        {
            TransportGlyph.Glyph = playing ? "\uE769" : "\uE768";
            var name = playing ? "暂停播放" : "开始播放";
            ToolTipService.SetToolTip(Transport, name + "  Ctrl+P");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Transport, name);
        });

    }

    private void UpdateSettingsIssue()
    {
        var issue = App.Core.SettingsIssue;
        bool desktop = App.Preferences.Status != Services.PreferenceStore.State.Ready;
        SettingsIssue.Visibility = issue != 0 || desktop ? Visibility.Visible : Visibility.Collapsed;
        SettingsIssueText.Text = issue == 0 ? "桌面设置暂时只读  ·  查看恢复选项" :
            Services.CoreSettings.Message(issue) + "  查看设备设置";
    }

    private void SettingsIssue_Click(object sender, RoutedEventArgs e)
    {
        if (App.Core.SettingsIssue != 0) ReviewDeviceFile();
        else SelectPage("Style");
    }

    internal void ReviewDeviceFile()
    {
        ShowPreferences(3);
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ContentFrame.Content is Views.BatteryPage page) page.OpenDeviceFile();
        });
    }
}
