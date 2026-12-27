using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace AirPodsDesktop.Services;

internal sealed record MediaArt(BitmapImage Image, SleeveTint Tint)
{
    public static async Task<MediaArt?> ReadAsync(IRandomAccessStream stream, double displayPixels,
        bool animate, CancellationToken cancellation)
    {
        if (stream.Size is 0 or > CoverPlan.ByteLimit) return null;
        cancellation.ThrowIfCancellationRequested();
        var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellation);
        var size = CoverPlan.For(decoder.OrientedPixelWidth, decoder.OrientedPixelHeight, displayPixels);
        if (size == default) return null;
        var tint = SleeveTint.Sunset;
        // Skip sampling unusually large source material. Display decode remains size constrained.
        if ((ulong)decoder.PixelWidth * decoder.PixelHeight <= 16_777_216)
        {
            try
            {
                var sample = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
                    new BitmapTransform { ScaledWidth = 12, ScaledHeight = 12 },
                    ExifOrientationMode.RespectExifOrientation, ColorManagementMode.ColorManageToSRgb).AsTask(cancellation);
                tint = SleeveTint.FromPixels(sample.DetachPixelData());
            }
            catch (Exception) when (!cancellation.IsCancellationRequested) { /* Sampling is optional. */ }
        }
        cancellation.ThrowIfCancellationRequested();
        stream.Seek(0);
        var bitmap = new BitmapImage
        {
            DecodePixelType = DecodePixelType.Physical,
            DecodePixelWidth = size.Width,
            DecodePixelHeight = size.Height,
            AutoPlay = animate
        };
        await bitmap.SetSourceAsync(stream).AsTask(cancellation);
        return new(bitmap, tint);
    }
}
