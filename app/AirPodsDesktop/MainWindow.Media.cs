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
        ShieldMedia.Visibility = Show(media.Enabled || media.Shield);
        if (!changed) return;
        _miniVersion++;
        MiniTitle.Text = MiniByline.Text = "";
        MiniPosition.Visibility = Visibility.Collapsed;
        if (ContentFrame.Content is Views.PlayerPage player) player.EnforcePrivacy();
        if (!media.ShowByDefault)
        {
            _panelVersion++;
            MediaTitle.Text = MediaArtist.Text = TimeCode.Text = "";
            PlaybackProgress.Visibility = Visibility.Collapsed;
        }
        if (NowPlayingPanel.IsOpen) NowPlayingPanel.Hide();
        if (_restoreSize.HasValue && _miniMode == 3) _ = RefreshMiniAsync();
    }

    private void ShieldMedia_Click(object sender, RoutedEventArgs e) => ApplyMediaVisibility(ShieldMedia.IsChecked);

    private void HideMedia()
    {
        if (App.Media.Enabled) ApplyMediaVisibility(true);
    }
}
