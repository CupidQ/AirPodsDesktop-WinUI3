using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private void Stage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var layout = PlayerLayout.ForWidth(e.NewSize.Width);
        bool wide = layout.SideBySide;
        Grid.SetColumnSpan(Jacket, wide ? 1 : 2);
        Grid.SetColumn(TrackPanel, wide ? 1 : 0);
        Grid.SetColumnSpan(TrackPanel, wide ? 1 : 2);
        Grid.SetRow(TrackPanel, wide ? 0 : 1);
        Jacket.Height = Jacket.Width = layout.CoverSize;
        var text = wide ? TextAlignment.Left : TextAlignment.Center;
        TitleButton.HorizontalContentAlignment = wide ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        TrackName.TextAlignment = Artist.TextAlignment = PlaybackState.TextAlignment = text;
        TrackName.FontSize = layout.Compact ? 22 : 26;
        TransportRow.Spacing = layout.Compact ? 4 : 14;
    }

    private void PlayerHeader_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 430;
        Grid.SetColumn(SourceBar, narrow ? 0 : 1);
        Grid.SetColumnSpan(SourceBar, narrow ? 2 : 1);
        Grid.SetRow(SourceBar, narrow ? 1 : 0);
        SourceBar.Width = narrow ? double.NaN : Math.Min(326, e.NewSize.Width * .55);
    }

    private void PresentSource(bool active)
    {
        ActiveSource.Visibility = SourceTools.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        NoSource.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        Sources.IsEnabled = active || Sources.Items.Count != 0;
        if (active && IsLoaded) _clock.Start();
        else _clock.Stop();
    }

    private bool _remainingTime;
    private void DrawDuration(TimeSpan elapsed)
    {
        bool hasDuration = _length > TimeSpan.Zero;
        TimeMode.Visibility = hasDuration ? Visibility.Visible : Visibility.Collapsed;
        DurationText.Text = hasDuration ? _remainingTime ? "−" + Stamp(_length - elapsed) : Stamp(_length) : "";
    }

    private void TimeMode_Click(object sender, RoutedEventArgs args)
    {
        _remainingTime = !_remainingTime;
        if (_seeking) PreviewClock(); else DrawDuration(_moment);
        MotionFx.Fade(DurationText);
    }

    private void PreviewClock()
    {
        var selected = _length * (Position.Value / 100);
        Clock.Text = "预览  " + Stamp(selected);
        DrawDuration(selected);
    }

    private void SyncSeeking(bool canSeek)
    {
        bool hasTimeline = _length > TimeSpan.Zero;
        QuickMark.IsEnabled = hasTimeline;
        Seek.IsEnabled = Position.IsEnabled = canSeek && hasTimeline;
        Position.Visibility = hasTimeline ? Visibility.Visible : Visibility.Collapsed;
        if (!Position.IsEnabled && !_busy) _seeking = false;
    }
}
