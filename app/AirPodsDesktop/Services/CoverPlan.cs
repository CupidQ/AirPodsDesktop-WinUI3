namespace AirPodsDesktop.Services;

/// <summary>Bound decoded dimensions even when a thumbnail is a tall poster or a panoramic image.</summary>
internal readonly record struct CoverPlan(int Width, int Height)
{
    public const ulong ByteLimit = 12 * 1024 * 1024;
    public const int MaxEdge = 768;
    public static CoverPlan For(uint width, uint height, double displayPixels)
    {
        if (width == 0 || height == 0 || !double.IsFinite(displayPixels) || displayPixels <= 0) return default;
        double edge = Math.Clamp(Math.Ceiling(displayPixels), 128, MaxEdge);
        var scale = Math.Min(1, Math.Min(edge / Math.Min(width, height), (double)MaxEdge / Math.Max(width, height)));
        return new(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }
}
