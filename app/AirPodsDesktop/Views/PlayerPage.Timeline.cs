using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private MediaTimeline _timeline;
    private static string Stamp(TimeSpan value) => MediaTime.Format(value);
    private void Tick()
    {
        try
        {
            _timeline = WindowsTimeline.Read(Current);
            if (!_timeline.Available)
            {
                _length = _moment = TimeSpan.Zero;
                SyncSeeking(false);
                _seeking = false;
                Chapter.Visibility = ChapterProgress.Visibility = TrackTicks.Visibility = Visibility.Collapsed;
                Clock.Text = "暂无进度";
                DrawDuration(TimeSpan.Zero);
                Remaining.Text = "";
                Position.Value = 0;
                return;
            }
            var elapsed = _timeline.Position;
            var length = _timeline.Duration;
            _moment = elapsed;
            bool resized = _length != length;
            _length = length;
            SyncSeeking(!_busy && _timeline.Seekable);
            if (resized) DrawTicks();
            RefreshChapter();
            Clock.Text = Stamp(elapsed);
            DrawDuration(elapsed);
            Remaining.Text = _timeline.UntilEnd() is { } left ? $"按当前速度还需 {Stamp(left)}" : "";
            if (_seeking) { PreviewClock(); return; }
            _autoPosition = true;
            Position.Value = 100 * elapsed.TotalSeconds / length.TotalSeconds;
            _autoPosition = false;
        }
        catch { Clock.Text = "会话不可用"; SyncSeeking(false); TimeMode.Visibility = Visibility.Collapsed; }
    }

    private bool _autoPosition;
    private bool _seeking
    {
        get => SeekPanel.Visibility == Visibility.Visible;
        set
        {
            if (value == _seeking) return;
            SeekPanel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (value) MotionFx.Arrive(SeekPanel, y: -5);
        }
    }
    private async void Seek_Click(object sender, RoutedEventArgs e)
    {
        await Command(async s =>
        {
            var line = s.GetTimelineProperties();
            if (line.MaxSeekTime <= line.MinSeekTime) return false;
            var time = line.StartTime + (line.EndTime - line.StartTime) * (Position.Value / 100);
            return await s.TryChangePlaybackPositionAsync(Math.Clamp(time.Ticks, line.MinSeekTime.Ticks, line.MaxSeekTime.Ticks));
        });
        _seeking = false;
    }

    private void ResetSeek_Click(object sender, RoutedEventArgs e) { _seeking = false; Tick(); }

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

}
