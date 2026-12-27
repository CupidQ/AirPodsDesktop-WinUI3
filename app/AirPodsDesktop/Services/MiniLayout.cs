namespace AirPodsDesktop.Services;

/// <summary>Client dimensions in effective pixels. Insets are reserved separately from the content.</summary>
internal readonly record struct MiniLayout(int Width, int Height)
{
    public static MiniLayout For(int mode, DesktopPreferences options, bool customTitle)
    {
        int width = options.MiniSize switch { 1 => 332, 2 => 540, _ => 390 };
        int panel = mode switch
        {
            1 => options.BarDensity switch { 1 => 54, 2 => 80, _ => 68 },
            2 => 236,
            3 => 238,
            _ => options.LargeNumbers ? 258 : 244
        };
        return new(width, panel + (customTitle ? 34 : 0));
    }

    public (int Width, int Height) AtScale(double scale, int maxWidth, int maxHeight)
    {
        if (!double.IsFinite(scale) || scale < .5) scale = 1;
        int Fit(int dimension, int maximum) =>
            (int)Math.Clamp(Math.Ceiling(dimension * scale), 1, Math.Max(1, maximum));
        return (Fit(Width, maxWidth), Fit(Height, maxHeight));
    }

    public static int Resolve(int mode, bool focus) =>
        mode is < 0 or > 3 || (mode == 2 && !focus) ? 0 : mode;

    public static int Cycle(int mode, bool focus) => mode switch
    {
        0 when focus => 2,
        0 or 2 => 3,
        3 => 1,
        _ => 0
    };

    public static int Neighbor(int mode, int direction, bool focus) => direction switch
    {
        -2 => 0,
        2 => 3,
        -1 => mode == 0 ? 3 : mode == 3 && focus ? 2 : 0,
        1 => mode == 3 ? 0 : mode == 0 && focus ? 2 : 3,
        _ => mode
    };
}
