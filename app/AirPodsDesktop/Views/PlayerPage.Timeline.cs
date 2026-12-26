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
            var old = _timeline;
            _timeline = WindowsTimeline.Read(Current);
            if (!_timeline.Available) { ClearProgress("暂无进度"); return; }
            if (_seeking && old.Available && (old.Start != _timeline.Start || old.Duration != _timeline.Duration))
            {
                _seeking = false;
                Message.Text = "可播放范围已改变，请重新选择位置。";
            }
            var elapsed = _timeline.Position;
            var length = _timeline.Duration;
            _moment = elapsed;
            bool resized = _length != length;
            _length = length;
            SyncSeeking(!_busy && _timeline.Seekable);
            if (resized)
            {
                _autoPosition = true;
                Position.StepFrequency = _timeline.Step(.1);
                Position.SmallChange = _timeline.Step(1);
                Position.LargeChange = _timeline.Step(15);
                DrawTicks();
            }
            RefreshChapter();
            UpdateMarkNavigation();
            Remaining.Text = _timeline.UntilEnd() is { } left ? $"按当前速度还需 {Stamp(left)}" : "";
            if (_seeking) { PreviewClock(); return; }
            Clock.Text = Stamp(elapsed);
            DrawDuration(elapsed);
            _autoPosition = true;
            Position.Value = 100 * elapsed.TotalSeconds / length.TotalSeconds;
        }
        catch { ClearProgress("会话不可用"); }
        finally { _autoPosition = false; }
    }

    private (TimeSpan At, bool Limited)? _lastPreview;
    private bool _autoPosition;
    private bool _seeking
    {
        get => SeekPanel.Visibility == Visibility.Visible;
        set
        {
            if (value == _seeking) return;
            _lastPreview = null;
            SeekPanel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (value) MotionFx.Arrive(SeekPanel, y: -5);
        }
    }
    private async void Seek_Click(object sender, RoutedEventArgs e)
    {
        if (!_seeking) return;
        await GoToAsync(_timeline.AtPercent(Position.Value));
        if (!_seeking && IsLoaded && Position.IsEnabled) Position.Focus(FocusState.Programmatic);
    }

    private void ResetSeek_Click(object sender, RoutedEventArgs e)
    {
        _seeking = false;
        Tick();
        if (Position.IsEnabled) Position.Focus(FocusState.Programmatic);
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
        _lastPreview = null;
        if (_seeking) PreviewClock(); else DrawDuration(_moment);
        MotionFx.Fade(DurationText);
    }

    private void PreviewClock()
    {
        var proposed = _timeline.AtPercent(Position.Value);
        var selected = _timeline.Seekable
            ? TimeSpan.FromTicks(Math.Clamp(proposed.Ticks, _timeline.Minimum.Ticks, _timeline.Maximum.Ticks)) : proposed;
        Seek.Content = selected == proposed ? "跳到此处" : "跳到边界";
        if (_lastPreview == (selected, proposed != selected)) return;
        _lastPreview = (selected, proposed != selected);
        Clock.Text = (selected == proposed ? "预览  " : "可跳到  ") + Stamp(selected);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Seek, "跳到 " + Stamp(selected));
        DrawDuration(selected);
    }


    private void ClearProgress(string status)
    {
        _timeline = default;
        _length = _moment = TimeSpan.Zero;
        SyncSeeking(false);
        _seeking = false;
        CloseChapterMenu();
        ChapterButton.Visibility = ChapterProgress.Visibility = TrackTicks.Visibility = Visibility.Collapsed;
        BackMark.IsEnabled = NextMark.IsEnabled = false;
        Clock.Text = status;
        DrawDuration(TimeSpan.Zero);
        Remaining.Text = "";
        Position.Value = 0;
    }

    private async void Position_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs args)
    {
        if (!_seeking || !Position.IsEnabled) return;
        if (ReferenceEquals(sender, Position) && args.Key == Windows.System.VirtualKey.Enter)
        {
            args.Handled = true;
            await GoToAsync(_timeline.AtPercent(Position.Value));
        }
        else if (args.Key == Windows.System.VirtualKey.Escape)
        {
            args.Handled = true;
            ResetSeek_Click(this, new RoutedEventArgs());
        }
    }
}
