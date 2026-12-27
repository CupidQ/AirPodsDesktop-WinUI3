using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private CancellationTokenSource? _loadingArt;

    private void CancelArt()
    {
        var old = _loadingArt;
        _loadingArt = null;
        old?.Cancel();
    }

    private async Task MetadataAsync(Session session, int revision)
    {
        CancelArt();
        if (_private || !App.Media.CanReveal) return;
        if (!_surfaceVisible) { _artPending = true; return; }
        using var load = _loadingArt = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        bool hasDetails = false;
        try
        {
            var details = await session.TryGetMediaPropertiesAsync().AsTask(load.Token);
            if (_private || !App.Media.CanReveal || revision != _revision || details == null) return;
            load.Token.ThrowIfCancellationRequested();
            SetCopyable(details.Title, details.Artist);
            hasDetails = true;
            if (!string.IsNullOrWhiteSpace(details.Title)) TrackName.Text = details.Title;
            MotionFx.Arrive(TrackName, y: 6);
            MotionFx.Arrive(Artist, 48, y: 5);
            Artist.Text = string.Join("  ·  ", new[] { details.Artist, details.AlbumTitle }
                .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.CurrentCultureIgnoreCase));
            if (App.Options.NoCovers || details.Thumbnail == null) { LastCover.Source = Cover.Source = null; return; }
            using var stream = await details.Thumbnail.OpenReadAsync().AsTask(load.Token);
            if (revision != _revision || _private || !App.Media.CanReveal || App.Options.NoCovers) return;
            load.Token.ThrowIfCancellationRequested();
            var pixels = Math.Max(194, Jacket.ActualWidth) * (XamlRoot?.RasterizationScale ?? 1);
            var art = await MediaArt.ReadAsync(stream, pixels, !App.Options.StaticCover && MotionFx.Enabled,
                load.Token);
            if (art == null) return;
            if (!load.IsCancellationRequested && revision == _revision && !_private && App.Media.CanReveal && !App.Options.NoCovers)
            {
                await DisplayArtAsync(art, load.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (!hasDetails && revision == _revision) Message.Text = "当前播放器未提供媒体信息";
        }
        finally
        {
            if (ReferenceEquals(load, _loadingArt)) _loadingArt = null;
            if (revision == _revision && _loadingArt == null)
            {
                LastCover.Source = null;
                if (Cover.Source == null) { SetTint(SleeveTint.Sunset); UpdateArtEffects(); }
            }
        }
    }


    private async Task DisplayArtAsync(MediaArt art, CancellationToken token)
    {
        Cover.Source = art.Image;
        SetTint(art.Tint);
        UpdateArtEffects();
        await MotionFx.CrossFadeAsync(Cover, StageTint, token);
        if (ReferenceEquals(Cover.Source, art.Image)) LastCover.Source = null;
    }

    private void UpdateArtEffects()
    {
        bool contrast = MotionFx.HighContrast;
        bool empty = Cover.Source == null && LastCover.Source == null;
        StageTint.Visibility = contrast ? Visibility.Collapsed : Visibility.Visible;
        SleeveArt.Visibility = !contrast && empty ? Visibility.Visible : Visibility.Collapsed;
        MonoArt.Visibility = contrast && empty ? Visibility.Visible : Visibility.Collapsed;
        if (Cover.Source is not Microsoft.UI.Xaml.Media.Imaging.BitmapImage bitmap || !bitmap.IsAnimatedBitmap) return;
        if (!_surfaceVisible || !MotionFx.Enabled || App.Options.StaticCover || XamlRoot is not { IsHostVisible: true }) bitmap.Stop();
        else bitmap.Play();
    }

    private bool _surfaceVisible = true;
    private bool _artPending;

    internal void SetPlayerVisible(bool visible)
    {
        if (_surfaceVisible == visible) return;
        _surfaceVisible = visible;
        if (!visible)
        {
            CloseChapterMenu();
            _clock.Stop();
            _artPending |= _loadingArt != null;
            CancelArt();
            LastCover.Source = null;
            ResetArtworkMotion();
            EndTemporaryReveal();
            return;
        }
        if (Current == null || !IsLoaded) return;
        if (_artPending)
        {
            _artPending = false;
            _ = MetadataAsync(Current, ++_revision);
        }
        Tick();
        UpdateArtEffects();
        _clock.Start();
    }

    private void ResetArtworkMotion()
    {
        if (Cover.Source is Microsoft.UI.Xaml.Media.Imaging.BitmapImage { IsAnimatedBitmap: true } image) image.Stop();
    }

    private void PrepareNextCover()
    {
        ResetArtworkMotion();
        CancelArt();
        if (!_private && !App.Options.NoCovers && !App.Options.StaticCover && MotionFx.Enabled && App.Options.FadeLevel != 2)
        {
            // Keep only the last visible frame when two changes arrive before decoding finishes.
            LastCover.Source = Cover.Source ?? LastCover.Source;
            Cover.Source = null;
        }
        else ClearArt();
    }

    private void ClearArt()
    {
        ResetArtworkMotion();
        CancelArt();
        LastCover.Source = Cover.Source = null;
        SetTint(SleeveTint.Sunset);
        UpdateArtEffects();
    }
}
