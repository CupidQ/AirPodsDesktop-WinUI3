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
        stream.Seek(0);
        var bitmap = new BitmapImage
        {
            DecodePixelType = DecodePixelType.Physical,
            DecodePixelWidth = size.Width,
            DecodePixelHeight = size.Height,
            AutoPlay = animate
        };
        await bitmap.SetSourceAsync(stream).AsTask(cancellation);
        return new(bitmap, SleeveTint.Sunset);
    }
}
