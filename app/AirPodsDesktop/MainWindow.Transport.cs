using AirPodsDesktop.Services;
using AirPodsDesktop.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private BarLayout? _bar;
    private (double Width, DesktopPreferences Preferences, bool Volume, bool Sleep)? _priorInputs;

    private void UpdateTracks(double width)
    {
        var p = App.Options;
        bool volume = Studio.Catalog.Enabled("volume");
        var available = width - BottomBar.Padding.Left - BottomBar.Padding.Right;
        if (_priorInputs is { } prior && prior.Width == available && ReferenceEquals(prior.Preferences, p)
            && prior.Sleep == _sleepAt.HasValue && prior.Volume == volume) return;
        _priorInputs = (available, p, volume, _sleepAt.HasValue);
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

    private void Transport_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element && Enum.TryParse<PlayerCommand>(element.Tag?.ToString(), out var command))
            _ = App.Playback.SendAsync(command);
    }

    private async void NowPlaying_Click(object sender, RoutedEventArgs e)
    {
        if (!Studio.Catalog.Enabled("mediaInfo")) { SelectPage("Components"); return; }
        _panelMedia.Clear();
        _panelVersion++;
        PreviewContent.Width = Math.Clamp(RootGrid.ActualWidth - 68, 210, 288);
        PanelOpen.Visibility = Show(Studio.Catalog.Enabled("player"));
        PanelSkip.Visibility = Visibility.Visible;
        SetPanelTransport(null);
        PanelState.Text = "系统播放器";
        MediaTitle.Text = App.Media.ShowByDefault ? "正在读取…" : "曲目信息已隐藏";
        _panelRevealed = false;
        RevealPanel.Visibility = Show(!App.Media.ShowByDefault && App.Media.CanReveal);
        MediaArtist.Visibility = Show(App.Media.Shield);
        MediaArtist.Text = App.Media.Shield ? "在更多菜单中关闭“本次隐藏所有曲目”即可显示" : "";
        PlaybackProgress.Visibility = Visibility.Collapsed;
        TimeCode.Visibility = Visibility.Collapsed;
        TimeCode.Text = "";
        NowPlayingPanel.ShowAt(sender is Button anchor ? anchor : Transport);
        if (App.Media.ShowByDefault) _mediaClock.Start();
        await RefreshMediaAsync();
    }

    private int _panelVersion;
    private bool _panelRevealed;
    private async void RevealPanel_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Media.CanReveal) return;
        _panelRevealed = true;
        RevealPanel.Visibility = Visibility.Collapsed;
        _mediaClock.Start();
        await RefreshMediaAsync();
    }

    private readonly DispatcherTimer _mediaClock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly MediaPreview _panelMedia = new();
    private bool _readingMedia;
    private async Task RefreshMediaAsync()
    {
        if (!App.Media.CanShow(App.Media.Version, _panelRevealed)) return;
        if (_readingMedia) return;
        _readingMedia = true;
        int request = _panelVersion, privacy = App.Media.Version;
        bool Valid() => _mediaClock.IsEnabled && request == _panelVersion && App.Media.CanShow(privacy, _panelRevealed);
        try
        {
            var frame = await App.Playback.PreviewAsync(_panelMedia, _panelRevealed);
            if (!Valid() || frame == null) return;
            if (MediaTitle.Text != frame.Caption.Title)
            {
                MediaTitle.Text = frame.Caption.Title;
                MotionFx.Arrive(MediaTitle, y: 4);
            }
            PanelState.Text = frame.State + frame.Rate;
            SetPanelTransport(frame);
            MediaArtist.Text = frame.Caption.Artist;
            MediaArtist.Visibility = Show(frame.Caption.Artist.Length > 0);
            PlaybackProgress.Visibility = Show(frame.Time.Available);
            PlaybackProgress.Value = frame.Progress;
            TimeCode.Text = frame.Clock;
            TimeCode.Visibility = Show(frame.Time.Available);
        }
        finally { _readingMedia = false; }
    }

    private void NowPlaying_Closed(object? sender, object args)
    {
        _panelVersion++;
        _mediaClock.Stop();
        _panelMedia.Clear();
        _panelRevealed = false;
        MediaTitle.Text = MediaArtist.Text = TimeCode.Text = "";
        PlaybackProgress.Visibility = Visibility.Collapsed;
        PlaybackProgress.Value = 0;
    }

    private DateTimeOffset? _sleepAt;
    private void Sleep_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem item || !int.TryParse(item.Tag?.ToString(), out var minutes)) return;
        _sleepAt = minutes == 0 ? null : DateTimeOffset.Now.AddMinutes(minutes);
        UpdateSleepControls();
    }

    private void CheckSleep()
    {
        if (_sleepAt is not { } at || DateTimeOffset.Now < at) return;
        _sleepAt = null;
        UpdateSleepControls();
        if (DateTimeOffset.Now - at < TimeSpan.FromMinutes(1)) App.Core.MediaPause();
    }

    private void Volume_Click(object sender, RoutedEventArgs e) => OpenVolume();

    private void OpenVolume() => OpenVolume(false);

    private void OpenVolume(bool mixer)
    {
        if (!Studio.Catalog.Enabled("volume")) return;
        var panel = new Flyout { Content = new VolumePanel(mixer) };
        FrameworkElement anchor = VolumeButton.Visibility == Visibility.Visible ? VolumeButton : MoreButton;
        if (_restoreSize.HasValue && MiniPanel.Visibility == Visibility.Visible && _miniMode != 1) anchor = MiniPin;
        panel.ShowAt(anchor);
    }
}
