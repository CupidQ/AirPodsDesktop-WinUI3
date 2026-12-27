namespace AirPodsDesktop.Services;

/// <summary>Stage width is the space left inside the page surface, after padding.</summary>
internal readonly record struct PlayerLayout(bool SideBySide, double CoverSize, bool Compact)
{
    public static PlayerLayout ForWidth(double width)
    {
        if (!double.IsFinite(width) || width <= 0) return new(false, 0, true);
        // Leave enough room to operate the seek confirmation row and a long title.
        bool wide = width >= 506;
        var size = wide ? Math.Clamp(width * .37, 180, 250)
            : Math.Min(width, Math.Clamp(width * .52, 122, 190));
        return new(wide, Math.Floor(size), width < 338);
    }
}
