using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class FocusPage
{
    private void Mini_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is MainWindow window) window.OpenFocusMini();
    }

    private void Stage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool stack = e.NewSize.Width < 550;
        bool tight = e.NewSize.Width < 260;
        Actions.Orientation = Adjustments.Orientation = tight ? Orientation.Vertical : Orientation.Horizontal;
        Presets.MaxWidth = Math.Clamp(e.NewSize.Width - 105, 92, 232);
        bool narrow = e.NewSize.Width < 480;
        Defaults.Orientation = e.NewSize.Width < 300 ? Orientation.Vertical : Orientation.Horizontal;
        ReviewActions.Orientation = e.NewSize.Width < 355 ? Orientation.Vertical : Orientation.Horizontal;
        Parameters.ColumnSpacing = narrow ? 0 : 12;
        Parameters.RowSpacing = narrow ? 10 : 0;
        var boxes = new[] { Minutes, Cycles, Rest };
        for (int i = 0; i < boxes.Length; i++)
        {
            Grid.SetColumn(boxes[i], narrow ? 0 : i);
            Grid.SetColumnSpan(boxes[i], narrow ? 3 : 1);
            Grid.SetRow(boxes[i], narrow ? i : 0);
        }
        Dial.Width = Dial.Height = Math.Clamp(e.NewSize.Width - 32, 120, stack ? 164 : 176);
        MiniLabel.Visibility = e.NewSize.Width < 390 ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumnSpan(Dial, stack ? 2 : 1);
        Grid.SetColumn(Session, stack ? 0 : 1);
        Grid.SetRow(Session, stack ? 1 : 0);
        Grid.SetColumnSpan(Session, stack ? 2 : 1);
        Stage.RowSpacing = stack ? 16 : 0;
        Stage.ColumnSpacing = stack ? 0 : 24;
        Stage.Padding = stack ? new Thickness(14, 16, 14, 16) : new Thickness(24, 20, 24, 20);
        Session.HorizontalAlignment = HorizontalAlignment.Stretch;
        Session.MaxWidth = stack ? 420 : double.PositiveInfinity;
    }

    private (int Total, int Completed, int Active) _rounds;

    private void Ring_ActualThemeChanged(FrameworkElement sender, object args)
    {
        _rounds = default;
        if (IsLoaded) RenderRounds();
    }

    private void RenderRounds()
    {
        int count = Timer.Active ? Timer.Rounds : ReadPlan(out var p) ? p.Rounds : 0;
        int done = Timer.Active ? Timer.Round - (Timer.Resting ? 0 : 1) : Timer.Duration > 0 ? count : 0;
        int current = Timer.Active && !Timer.Resting ? Timer.Round - 1 : -1;
        if (_rounds == (count, done, current)) return;
        _rounds = (count, done, current);
        RoundsTrack.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        RoundsTrack.Children.Clear();
        RoundsTrack.ColumnDefinitions.Clear();
        if (count <= 1) return;
        for (int i = 0; i < count; i++)
        {
            RoundsTrack.ColumnDefinitions.Add(new ColumnDefinition());
            var segment = new Border
            {
                Background = Ring.Foreground,
                CornerRadius = new CornerRadius(3),
                BorderBrush = Ring.Foreground,
                BorderThickness = new Thickness(1),
                Opacity = MotionFx.HighContrast || i < done ? 1 : i == current ? .65 : .2
            };
            if (MotionFx.HighContrast && i >= done)
            {
                segment.Background = null;
                if (i == current) segment.BorderThickness = new Thickness(2);
            }
            Grid.SetColumn(segment, i);
            RoundsTrack.Children.Add(segment);
            if (i == current) MotionFx.Fade(segment, .2f);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(RoundsTrack, $"已完成 {done} 轮，共 {count} 轮");
    }

    private (int Round, bool Active, bool Resting, bool Paused, bool Waiting)? _lastPhase;

    private void Transition()
    {
        var next = (Timer.Round, Timer.Active, Timer.Resting, Timer.Paused, Timer.Waiting);
        if (next == _lastPhase) return;
        if (_lastPhase is { } last)
        {
            MotionFx.Arrive(Phase, y: 6);
            if (last.Active != next.Active || last.Resting != next.Resting || last.Round != next.Round)
                MotionFx.Pop(Dial, 1.035f);
            if (!Timer.Active && FinishPanel.IsOpen) FinishPanel.Hide();
        }
        _lastPhase = next;
    }

    private void TimeTable_Expanding(Expander sender, ExpanderExpandingEventArgs args) => FillSchedule();

    private void FillSchedule()
    {
        if (!ReadPlan(out var plan)) { Schedule.Text = "请先填写有效计划。"; return; }
        if (Timer.Active && (Timer.Paused || Timer.Waiting))
        {
            Schedule.Text = "计时恢复后会重新估算时间。";
            return;
        }
        var now = DateTimeOffset.Now;
        if (Timer.Active) plan = Timer.Plan;
        string intro = Timer.Active ? "剩余专注时间段" : "现在开始且不中断的预计时间";
        string text = intro + Environment.NewLine + string.Join(Environment.NewLine,
            plan.Upcoming(now, Timer).Select(s =>
                $"{s.Round}    {s.From.ToLocalTime():MM-dd HH:mm} 至 {s.Until.ToLocalTime():MM-dd HH:mm}"));
        if (Schedule.Text != text) Schedule.Text = text;
    }

    private void SessionOption_Click(object sender, RoutedEventArgs e)
    {
        if (Timer.Active)
        {
            Timer.Quiet = Quiet.IsChecked == true;
            Timer.PauseMedia = PauseMedia.IsChecked == true;
        }
        DescribeOptions();
    }

    private void DescribeOptions()
    {
        var labels = new List<string>(3);
        if (WearOnly.IsChecked == true) labels.Add("佩戴计时");
        if (PauseMedia.IsChecked == true) labels.Add("轮末暂停播放");
        if (Quiet.IsChecked == true) labels.Add("静默");
        Options.Header = labels.Count == 0 ? "佩戴、播放与提醒" : string.Join("  ·  ", labels);
    }
}
