using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private void ApplyMediaVisibility(bool shield)
    {
        var media = App.Media;
        bool changed = media.Configure(Studio.Catalog.Enabled("mediaInfo"), App.Options.ConcealTracks, shield);
        ShieldMedia.IsChecked = media.Shield;
        QuickMediaGlyph.Glyph = media.Shield ? "\uE72E" : "\uE8D6";
        var status = media.Shield ? "正在播放，已隐藏曲目" : "正在播放";
        MorePlaying.Text = status;
        ToolTipService.SetToolTip(QuickPlaying, status + "    Ctrl+I");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(QuickPlaying, status);
        ShieldMedia.Visibility = Show(media.Enabled || media.Shield);
        if (!changed) return;
        _miniMedia.Clear();
        _panelMedia.Clear();
        _miniVersion++;
        MiniTitle.Text = MiniByline.Text = MiniMediaTime.Text = "";
        ToolTipService.SetToolTip(MiniMediaTime, null);
        MiniPosition.Visibility = Visibility.Collapsed;
        if (ContentFrame.Content is Views.PlayerPage player) player.EnforcePrivacy();
        if (!media.ShowByDefault)
        {
            _panelVersion++;
            MediaTitle.Text = MediaArtist.Text = TimeCode.Text = PanelState.Text = "";
            ToolTipService.SetToolTip(PlaybackProgress, null);
            PlaybackProgress.Visibility = Visibility.Collapsed;
        }
        if (NowPlayingPanel.IsOpen) NowPlayingPanel.Hide();
        if (_restoreBounds.HasValue && _miniMode == 3) _ = RefreshMiniAsync();
    }

    private void ShieldMedia_Click(object sender, RoutedEventArgs e) => ApplyMediaVisibility(ShieldMedia.IsChecked);

    private void HideMedia()
    {
        if (App.Media.Enabled) ApplyMediaVisibility(true);
    }

    private void OnTrackInvalidated()
    {
        _miniMedia.Clear();
        _panelMedia.Clear();
        if (_mediaClock.IsEnabled)
        {
            SetPanelTransport(null);
            PanelSkip.Visibility = Visibility.Collapsed;
            PanelState.Text = "系统播放器";
            ToolTipService.SetToolTip(PlaybackProgress, null);
            MediaTitle.Text = "正在切换…";
            MediaArtist.Text = TimeCode.Text = "";
            PlaybackProgress.Visibility = Visibility.Collapsed;
            _ = RefreshMediaAsync();
        }
        if (MiniExposed && App.Media.ShowByDefault)
        {
            MiniTitle.Text = "正在切换…";
            MiniMediaTime.Text = "";
            ToolTipService.SetToolTip(MiniMediaTime, null);
            MiniSeekControls.Visibility = Visibility.Collapsed;
            MiniHeading.Text = "播放器";
            MiniByline.Text = "";
            MiniPosition.Visibility = Visibility.Collapsed;
            _ = RefreshMiniAsync();
        }
    }

    private void SetPanelTransport(MediaFrame? frame)
    {
        PanelToggle.IsEnabled = frame?.Controls?.Toggle ?? true;
        PanelPrevious.IsEnabled = frame?.Controls?.Previous ?? true;
        PanelNext.IsEnabled = frame?.Controls?.Next ?? true;
        bool playing = frame?.Playing == true;
        string label = frame == null ? "播放或暂停" : playing ? "暂停" : "播放";
        PanelToggleIcon.Glyph = playing ? "\uE769" : "\uE768";
        ToolTipService.SetToolTip(PanelToggle, label);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PanelToggle, label);
        PanelSkip.Visibility = Show(frame == null || frame.Time.Seekable);
    }

    private void RenderPreviewFrame(MediaFrame frame)
    {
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
        ToolTipService.SetToolTip(PlaybackProgress, frame.Time.UntilEnd() is { } left ?
            "按当前速度还需 " + MediaTime.Format(left) : null);
    }
}
