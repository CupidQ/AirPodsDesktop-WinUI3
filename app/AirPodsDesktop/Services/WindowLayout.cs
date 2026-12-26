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
}
