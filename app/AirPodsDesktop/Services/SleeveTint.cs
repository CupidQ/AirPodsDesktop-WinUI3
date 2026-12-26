namespace AirPodsDesktop.Services;

internal readonly record struct SleeveTint(byte Red, byte Green, byte Blue)
{
    public static readonly SleeveTint Sunset = new(211, 47, 103);

    // A tiny BGRA sample. Transparent borders and near-grey text must not dominate.
    public static SleeveTint FromPixels(ReadOnlySpan<byte> pixels)
    {
        long weight = 0, red = 0, green = 0, blue = 0;
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < 96) continue;
            int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
            var spread = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            if (spread < 28) continue;
            int w = spread * spread;
            red += r * w;
            green += g * w;
            blue += b * w;
            weight += w;
        }
        return weight == 0 ? Sunset : new((byte)(red / weight), (byte)(green / weight), (byte)(blue / weight));
    }
}
