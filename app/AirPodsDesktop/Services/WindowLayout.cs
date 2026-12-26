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

    public WindowRect Arrange(WindowRect area, string layout, double scale)
    {
        if (area.Width <= 0 || area.Height <= 0) return this;
        var safe = Inside(area);
        int split = Math.Max(1, area.Width / 2);
        int side = Pixels(448, scale, area.Width);
        return layout switch
        {
            "Left" => area with { Width = split },
            "Right" => area with { X = Add(area.X, area.Width / 2), Width = area.Width - area.Width / 2 },
            "Sidebar" => area with { X = Add(area.X, area.Width - side), Width = side },
            _ => safe with
            {
                X = Add(area.X, (area.Width - safe.Width) / 2),
                Y = Add(area.Y, (area.Height - safe.Height) / 2)
            }
        };
    }

    private static int Pixels(int dips, double scale, int limit) =>
        (int)Math.Clamp(Math.Round(dips * (double.IsFinite(scale) && scale >= .5 ? scale : 1)), 1, limit);

    public WindowRect Dock(WindowRect area, string? corner, double scale)
    {
        var safe = Inside(area);
        if (corner is not ("LT" or "RT" or "LB" or "RB") || area.Width <= 0 || area.Height <= 0)
            return safe;
        int gap = Pixels(16, scale, int.MaxValue);
        int dx = area.Width - safe.Width, dy = area.Height - safe.Height;
        int marginX = Math.Min(gap, dx / 2), marginY = Math.Min(gap, dy / 2);
        return safe with
        {
            X = Add(area.X, corner[0] == 'R' ? dx - marginX : marginX),
            Y = Add(area.Y, corner[1] == 'B' ? dy - marginY : marginY)
        };
    }

    // Ignore the rounding error from a DPI transition. An intentional drag releases the anchor.
    public bool Near(WindowRect previous) =>
        Math.Abs((long)previous.X - X) <= 2 && Math.Abs((long)previous.Y - Y) <= 2;

    public bool TitleVisible(WindowRect area)
    {
        long overlap = Math.Min((long)area.X + area.Width, (long)X + Width) - Math.Max(area.X, X);
        return Y >= area.Y && (long)Y + Math.Min(32, Height) <= (long)area.Y + area.Height &&
            overlap >= Math.Min(140, Width);
    }
}
