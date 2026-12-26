using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private async Task MetadataAsync(Session session, int revision)
    {
        if (_private || !App.Media.CanReveal) return;
        try
        {
            var details = await session.TryGetMediaPropertiesAsync();
            if (_private || !App.Media.CanReveal || revision != _revision || details == null) return;
            SetCopyable(details.Title, details.Artist);
            if (!string.IsNullOrWhiteSpace(details.Title)) TrackName.Text = details.Title;
            MotionFx.Arrive(TrackName, y: 6);
            MotionFx.Arrive(Artist, 48, y: 5);
            Artist.Text = string.Join("  ·  ", new[] { details.Artist, details.AlbumTitle }.Where(x=>!string.IsNullOrWhiteSpace(x)));
            if (App.Options.NoCovers || details.Thumbnail == null) { LastCover.Source = Cover.Source = null; return; }
            using var stream = await details.Thumbnail.OpenReadAsync();
            if (revision != _revision || _private || !App.Media.CanReveal || App.Options.NoCovers) return;
            var pixels = Math.Max(194, Jacket.ActualWidth) * (XamlRoot?.RasterizationScale ?? 1);
            var art = await MediaArt.ReadAsync(stream, pixels, !App.Options.StaticCover && MotionFx.Enabled,
                CancellationToken.None);
            if (art == null) return;
            if (revision == _revision && !_private && App.Media.CanReveal && !App.Options.NoCovers)
            {
                Cover.Source = art.Image;
                SetTint(art.Tint);
                if (!App.Options.StaticCover && MotionFx.Enabled && App.Options.FadeLevel != 2)
                {
                    MotionFx.Fade(Cover, 0);
                    await Task.Delay(330);
                }
                if (revision == _revision) LastCover.Source = null;
            }
        }
        catch { if (revision == _revision) Message.Text = "当前播放器未提供媒体信息"; }
        finally
        {
            if (revision == _revision)
            {
                LastCover.Source = null;
                if (Cover.Source == null) SetTint(SleeveTint.Sunset);
            }
        }
    }

}
