using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class FocusPage : Page
{
    private static ListeningTimer Timer => App.Timer;

    public FocusPage()
    {
        InitializeComponent();
        GoalName.Visibility = Timer.Journal ? Visibility.Visible : Visibility.Collapsed;
        GoalName.Text = Timer.Subject;
        RenderJournal(true);
        Minutes.Value = App.Options.FocusWork;
        Cycles.Value = App.Options.FocusCycles;
        Rest.Value = App.Options.FocusRest;
        if (Timer.Duration > 0)
        {
            Minutes.Value = Timer.WorkMinutes;
            Rest.Value = Timer.RestMinutes;
            Cycles.Value = Timer.Rounds;
        }
        Quiet.IsChecked = Timer.Quiet;
        PauseMedia.IsChecked = Timer.PauseMedia;
        WearOnly.IsChecked = Timer.WearOnly;
        DescribeOptions();
        Loaded += (_, _) => { Timer.Changed += Update; Update(); };
        Unloaded += (_, _) => Timer.Changed -= Update;
    }

    private void Launch_Click(object sender, RoutedEventArgs e)
    {
        if (!Studio.Catalog.Enabled("focus") || Timer.Active || !ReadPlan(out var plan)) return;
        UndoPreset.Visibility = Visibility.Collapsed;
        _previousPlan = null;
        Timer.WearOnly = WearOnly.IsChecked == true;
        Timer.PauseMedia = PauseMedia.IsChecked == true;
        Timer.Quiet = Quiet.IsChecked == true;
        Timer.Subject = Timer.Journal ? GoalName.Text.Trim() : "";
        if (Timer.Journal) GoalName.Text = Timer.Subject;
        Timer.Start(plan.Work, Environment.TickCount64, plan.Rounds, plan.Rest,
            App.Core.IsScannerRunning && App.Core.GetState()?.IsAnyInEar == true);
        Hold.Focus(FocusState.Keyboard);
        Scroller.ChangeView(null, 0, null, true);
    }

    private bool _wasCounting;
    private string? _lastShownClock;

    private void Update()
    {
        RenderJournal();
        RenderRounds();
        Transition();
        string subject = Timer.Journal && Timer.Active ? Timer.Subject : "";
        if (ActiveGoal.Text != subject)
        {
            ActiveGoal.Text = subject;
            ActiveGoal.Visibility = subject.Length != 0 ? Visibility.Visible : Visibility.Collapsed;
            ToolTipService.SetToolTip(ActiveGoal, subject.Length == 0 ? null : subject);
        }
        bool returnToStart = !Timer.Active && _wasCounting &&
            (Hold.FocusState == FocusState.Keyboard || Finish.FocusState == FocusState.Keyboard ||
             Extend.FocusState == FocusState.Keyboard || Shorten.FocusState == FocusState.Keyboard);
        string phase = Timer.Active ? "正在专注" : Timer.Duration > 0 ? "专注完成" : "准备好了";
        Time.Text = Timer.Duration > 0 ? Timer.Clock : Work == 0 ? "—" : $"{Work:00}:00";
        Time.FontSize = Time.Text.Length > 5 ? 30 : 36;
        Launch.IsEnabled = !Timer.Active && ReadPlan(out _);
        if (Timer.Duration == 0) Launch.Content = "开始专注";
        Presets.IsEnabled = !Timer.Active;
        Minutes.IsEnabled = Cycles.IsEnabled = !Timer.Active;
        Rest.IsEnabled = !Timer.Active && Cycles.Value > 1;
        Launch.Visibility = Timer.Active ? Visibility.Collapsed : Visibility.Visible;
        Finish.Visibility = Hold.Visibility = Timer.Active ? Visibility.Visible : Visibility.Collapsed;
        if (returnToStart) Launch.Focus(FocusState.Keyboard);
        UpdateReviewActions();
        GoalName.IsEnabled = SavePlan.IsEnabled = Reload.IsEnabled = !Timer.Active;
        if (Timer.Active && WearOnly.IsChecked != Timer.WearOnly)
        {
            WearOnly.IsChecked = Timer.WearOnly;
            DescribeOptions();
        }
        if (_lastShownClock != Time.Text || _wasCounting != Timer.Active)
        {
            _lastShownClock = Time.Text;
            _wasCounting = Timer.Active;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Time,
                Timer.Active ? $"本轮剩余 {Time.Text}" : Timer.Duration > 0 ? "计划已完成" : $"每轮 {Work} 分钟");
        }
        Total.Text = $"本次运行已完成 {Timer.CompletedRounds} 轮，累计专注 {TimeSpan.FromMilliseconds(Timer.CompletedMs).TotalMinutes:0.#} 分钟。";
        if (ReadPlan(out var plan))
        {
            if (TimeTable.IsExpanded) FillSchedule();
            Estimate.Text = Timer.Active ? $"计划共 {Timer.Rounds} 轮  ·  当前第 {Timer.Round} 轮" :
                plan.Rounds == 1 ? $"单轮 {plan.Work} 分钟，无需设置轮间休息" :
                $"专注 {plan.WorkTotal} 分钟  ·  休息 {plan.RestTotal} 分钟  ·  共 {plan.Minutes} 分钟";
        }
        else
        {
            Estimate.Text = "请填写整数分钟和轮数。";
            Schedule.Text = "";
        }
        bool backToHold = Timer.Active &&
            ((!Timer.Resting && SkipRest.FocusState == FocusState.Keyboard) ||
             (!Timer.Waiting && IgnoreWear.FocusState == FocusState.Keyboard));
        IgnoreWear.Visibility = Timer.Active && Timer.Waiting ? Visibility.Visible : Visibility.Collapsed;
        SkipRest.Visibility = Timer.Active && Timer.Resting ? Visibility.Visible : Visibility.Collapsed;
        Adjustments.Visibility = Timer.Active ? Visibility.Visible : Visibility.Collapsed;
        Shorten.IsEnabled = Timer.Active && Timer.Left > 300_000;
        Extend.IsEnabled = Timer.Active && Timer.Duration <= 175 * 60_000;
        var now = DateTimeOffset.Now;
        Due.Text = Timer.Active && !Timer.Paused ?
            $"本轮至 {FocusPlan.LocalEnd(now, Timer.Left)}  ·  计划至 {FocusPlan.LocalEnd(now, Timer.Remaining)}" : "";
        Ring.Value = Timer.Duration == 0 ? 0 : (Timer.Duration - Timer.Left) * 100d / Timer.Duration;
        Finish.IsEnabled = Hold.IsEnabled = Timer.Active;
        if (backToHold) Hold.Focus(FocusState.Keyboard);
        Hold.Content = Timer.Paused ? "继续" : "暂停";
        if (Timer.Active && Timer.Resting) phase = "休息中";
        if (Timer.Active && Timer.Waiting)
        {
            phase = "等待戴上耳机";
            Due.Text = App.Core.IsScannerRunning ? "戴上任一只耳机后继续" : "扫描已暂停，可按 Ctrl+B 恢复扫描";
        }
        if (Timer.Active && Timer.Paused)
        {
            phase = Timer.InterruptedBySleep ? "系统中断后已暂停" : "已暂停";
            Due.Text = Timer.InterruptedBySleep ? "中断时间未计入，点继续恢复。" : "";
        }
        if (Phase.Text != phase) Phase.Text = phase;
        DialCaption.Text = Timer.Active ? $"第 {Timer.Round} / {Timer.Rounds} 轮" :
            Timer.Duration > 0 ? "已完成" : "分钟";
        if (Timer.Duration > 0 && !Timer.Active)
        {
            Launch.Content = "再来一次";
            Due.Text = $"已完成全部 {Timer.Rounds} 轮  ·  修改计划可重新开始";
        }
        else if (!Timer.Active && ReadPlan(out var preview))
            Due.Text = $"共 {preview.Rounds} 轮  ·  {preview.Minutes} 分钟  ·  预计 {FocusPlan.LocalEnd(now, preview.Minutes * 60_000L)} 完成";
        Overall.Visibility = Timer.Active ? Visibility.Visible : Visibility.Collapsed;
        Overall.Text = Timer.Active
            ? $"还需专注 {MediaTime.Format(TimeSpan.FromMilliseconds(Timer.WorkLeft + 999))}  ·  休息 {MediaTime.Format(TimeSpan.FromMilliseconds(Timer.RestLeft + 999))}"
            : "";
    }

    private void Hold_Click(object sender, RoutedEventArgs e) => Timer.Pause(Environment.TickCount64);

    private void FinishPanel_Opening(object sender, object e)
    {
        StopDetail.Text = Timer.Resting ? "要停止后续轮次吗？已完成的计时会保留。" :
            "结束后会保留已完成的轮次，本轮尚未完成的时间不计入回顾。";
    }

    private void Finish_Click(object sender, RoutedEventArgs e)
    {
        FinishPanel.Hide();
        if (Timer.Active) Timer.Stop();
        Launch.Focus(FocusState.Keyboard);
    }

    private bool ReadPlan(out FocusPlan plan) => FocusPlan.TryRead(Minutes.Value, Cycles.Value, Rest.Value, out plan);
    private int Work => ReadPlan(out var plan) ? plan.Work : 0;
    private FocusPlan? _previousPlan;
    private void UndoPreset_Click(object sender, RoutedEventArgs e)
    {
        if (Timer.Active || _previousPlan is not { } previous) return;
        ApplyPlan(previous);
        _previousPlan = null;
        UndoPreset.Visibility = Visibility.Collapsed;
        Presets.Focus(FocusState.Keyboard);
    }

    private bool _applying;
    private void ApplyPlan(FocusPlan plan)
    {
        _applying = true;
        try { (Minutes.Value, Cycles.Value, Rest.Value) = (plan.Work, plan.Rounds, plan.Rest); }
        finally { _applying = false; }
        if (IsLoaded)
        {
            RefreshPlan();
            MotionFx.Arrive(Estimate, y: 4);
        }
    }

    private void Minutes_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (!IsLoaded || _applying) return;
        _previousPlan = null;
        UndoPreset.Visibility = Visibility.Collapsed;
        RefreshPlan();
    }

    private void RefreshPlan()
    {
        PlanStatus.Visibility = Visibility.Collapsed;
        if (!Timer.Active && Timer.Duration > 0) Timer.Stop();
        else Update();
    }
    private void Extend_Click(object sender, RoutedEventArgs e)
    {
        if (Timer.Duration <= 175 * 60_000) Timer.Adjust(5);
    }
    private void Shorten_Click(object sender, RoutedEventArgs e)
    {
        if (Timer.Left > 300_000) Timer.Adjust(-5);
    }
    private void SkipRest_Click(object sender, RoutedEventArgs e) => Timer.SkipRest(Environment.TickCount64);

    private void Preset_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Timer.Active || sender is not ComboBox { SelectedIndex: >= 0 } box) return;
        _previousPlan = ReadPlan(out var previous) ? previous : null;
        ApplyPlan(box.SelectedIndex switch
        {
            0 => new(15, 1, 0), 1 => new(25, 4, 5), _ => new FocusPlan(50, 2, 10)
        });
        UndoPreset.Visibility = _previousPlan != null && ReadPlan(out var applied) && applied != _previousPlan
            ? Visibility.Visible : Visibility.Collapsed;
        box.SelectedIndex = -1;
    }

    private void WearOnly_Click(object sender, RoutedEventArgs e)
    {
        Timer.SetWearRequirement(WearOnly.IsChecked == true, Environment.TickCount64,
            App.Core.IsScannerRunning && App.Core.GetState()?.IsAnyInEar == true);
        DescribeOptions();
    }

    private void IgnoreWear_Click(object sender, RoutedEventArgs e)
    {
        if (!Timer.Waiting) return;
        Timer.SetWearRequirement(false, Environment.TickCount64, false);
        Hold.Focus(FocusState.Keyboard);
    }
}
