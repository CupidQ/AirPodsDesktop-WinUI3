namespace AirPodsDesktop.Services;

/// <summary>Allocation in effective pixels after padding. More and play are always present.</summary>
internal readonly record struct BarLayout(bool Center, bool Name, bool Tracks, bool Volume,
    bool Scan, bool NowPlaying, bool Sleep, bool DeviceIcon)
{
    public static BarLayout Fit(double width, DesktopPreferences options, bool volume, bool playback, bool sleep)
    {
        var remaining = width - 112; // play, overflow and grid gaps
        bool Take(int space)
        {
            if (remaining < space) return false;
            remaining -= space;
            return true;
        }
        bool center = width >= 680;
        bool name = Take(112);
        if (!name) return default;
        bool sound = volume && Take(46);
        bool scanner = !options.HideScan && Take(46);
        bool skip = !options.HideTracks && Take(92);
        bool playing = playback && center;
        bool timer = sleep && Take(96);
        if (center && timer && width < 734) playing = false;
        return new(center, name, skip, sound, scanner, playing, timer, center && width >= 760);
    }
}
