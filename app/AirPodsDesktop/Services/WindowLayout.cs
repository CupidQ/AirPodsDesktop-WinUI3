namespace AirPodsDesktop.Services;

/// <summary>Screen coordinates in physical pixels. Work areas may start left of or above the primary screen.</summary>
internal readonly record struct WindowRect(int X, int Y, int Width, int Height)
{
    public WindowRect Inside(WindowRect area)
    {
        if (area.Width <= 0 || area.Height <= 0) return this;
        int width = Math.Clamp(Width, 1, area.Width);
        int height = Math.Clamp(Height, 1, area.Height);
        int x = Math.Clamp(X, area.X, Add(area.X, area.Width - width));
        int y = Math.Clamp(Y, area.Y, Add(area.Y, area.Height - height));
        return new(x, y, width, height);
    }

    private static int Add(int origin, int offset) => (int)Math.Min(int.MaxValue, (long)origin + offset);
}
