using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Entry = AirPodsDesktop.Services.ListeningTimer.Entry;

namespace AirPodsDesktop.Views;

public sealed partial class FocusPage
{
    private int _version = -1;
    private Entry[] _filtered = [];
    private long _minute;
    private void RenderJournal(bool force = false)
    {
        Review.Visibility = GoalName.Visibility = Timer.Journal ? Visibility.Visible : Visibility.Collapsed;
        long minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
        if (!force && _version == Timer.JournalVersion && (_minute == minute || Period.SelectedIndex <= 0)) return;
        bool showRestore = Timer.CanUndoRemove && Timer.Journal;
        _version = Timer.JournalVersion;
        _minute = minute;
        UndoRemove.Visibility = showRestore ? Visibility.Visible : Visibility.Collapsed;
        if (!Timer.Journal)
        {
            _filtered = [];
            RoundList.ItemsSource = null;
            Distribution.Children.Clear();
            ReviewMessage.Text = Summary.Text = GoalName.Text = Query.Text = "";
            ResetCopyMode();
            return;
        }
        var query = new FocusQuery(Query.Text, Period.SelectedIndex, SortRounds.SelectedIndex, ContinuousOnly.IsChecked == true);
        ResetReview.Visibility = string.IsNullOrWhiteSpace(Query.Text) && Period.SelectedIndex == 0 &&
            ContinuousOnly.IsChecked != true ? Visibility.Collapsed : Visibility.Visible;
        var selected = RoundList.SelectedItem as Entry;
        RoundList.ItemsSource = _filtered = query.Apply(Timer.Log, DateTimeOffset.Now);
        if (selected != null) RoundList.SelectedItem = _filtered.FirstOrDefault(r => r.Id == selected.Id);
        RoundList.Visibility = _filtered.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ReviewActions.Visibility = Anonymous.Visibility = _filtered.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_filtered.Length == 0) ResetCopyMode();
        RenderTarget();
        Distribution.Children.Clear();
        if (TaskBreakdown.IsExpanded) RenderDistribution();
        Coverage.Text = Timer.Log.Count == 0 ? "完成一轮后，回顾会出现在这里。" :
            $"已选范围 {_filtered.Length} / {Timer.Log.Count} 轮  ·  未手动暂停 {_filtered.Count(r => r.Interruptions == 0)} 轮";
        if (_filtered.Length == 0 && Timer.Log.Count > 0) Coverage.Text = "请尝试清除筛选或更改任务关键词。";
        Summary.Text = Timer.Log.Count == 0 ? "暂无回顾" : FocusReview.Summary(_filtered);
        UpdateReviewActions();
    }
    internal void RefreshReviewTime()
    {
        if (Review.IsExpanded && Period.SelectedIndex > 0) RenderJournal();
    }

    private void Review_Expanding(Expander sender, ExpanderExpandingEventArgs args) => RenderJournal();

    private bool _changingFilters;
    private void ResetReview_Click(object sender, RoutedEventArgs e)
    {
        _changingFilters = true;
        try
        {
            Period.SelectedIndex = 0;
            ContinuousOnly.IsChecked = false;
            Query.Text = "";
        }
        finally { _changingFilters = false; }
        RenderJournal(true);
        Query.Focus(FocusState.Keyboard);
    }

    private void Query_Changed(object sender, TextChangedEventArgs e) { if (IsLoaded && !_changingFilters) RenderJournal(true); }
    private void Review_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded && !_changingFilters) RenderJournal(true); }
    private void Continuous_Click(object sender, RoutedEventArgs e) => RenderJournal(true);
    private void Target_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (IsLoaded) RenderTarget();
    }

    private void RenderTarget()
    {
        long elapsed = _filtered.Sum(row => row.Milliseconds);
        if (!double.IsFinite(Target.Value) || Target.Value < 1 || Target.Value != Math.Truncate(Target.Value))
        {
            TargetStatus.Text = "请填写整数分钟。";
            TargetProgress.Value = 0;
            return;
        }
        long goal = (long)Target.Value * 60000;
        TargetProgress.Value = Math.Min(100, elapsed * 100d / goal);
        TargetStatus.Text = elapsed == goal ? "刚好达成目标" : elapsed > goal
            ? $"已超过目标 {FocusReview.Elapsed(elapsed - goal)}"
            : $"还差 {FocusReview.Elapsed(goal - elapsed)}";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(TargetProgress, TargetStatus.Text);
    }

    private void Reapply_Click(object sender, RoutedEventArgs e)
    {
        if (RoundList.SelectedItem is not Entry row) { ReviewMessage.Text = "请先选择一轮"; return; }
        if (Timer.Active) return;
        UndoPreset.Visibility = Visibility.Collapsed;
        _previousPlan = null;
        ApplyPlan(FocusPlan.Create((int)Math.Round(row.Milliseconds / 60_000d), 1, 0));
        GoalName.Text = row.Subject;
        Scroller.ChangeView(null, 0, null, !MotionFx.Enabled);
        ReviewMessage.Text = "已填入时长及任务名，点击开始即可复用。";
        Launch.Focus(FocusState.Keyboard);
    }

    private void Anonymous_Click(object sender, RoutedEventArgs e) =>
        CopyWarning.Visibility = Anonymous.IsChecked == false ? Visibility.Visible : Visibility.Collapsed;

    private void ResetCopyMode()
    {
        Anonymous.IsChecked = true;
        CopyWarning.Visibility = Visibility.Collapsed;
    }

    private void CopyReview_Click(object sender, RoutedEventArgs e)
    {
        if (Period.SelectedIndex > 0) RenderJournal(true);
        if (_filtered.Length == 0) { ReviewMessage.Text = "暂无记录可复制"; return; }
        bool anonymous = Anonymous.IsChecked != false;
        ReviewMessage.Text = PrivateClipboard.Copy(FocusReview.Export(_filtered, anonymous))
            ? anonymous ? "已复制回顾，未包含任务名" : "已复制回顾，包含任务名"
            : "无法使用受限剪贴板，未复制。";
        ResetCopyMode();
    }

    private void RemoveRound_Click(object sender, RoutedEventArgs e)
    {
        if (RoundList.SelectedItem is not Entry row) { ReviewMessage.Text = "请先选择一轮"; return; }
        if (!Timer.Remove(row)) { RenderJournal(true); return; }
        RenderJournal(true);
        ReviewMessage.Text = "已移除该项，累计计时保持不变。";
    }

    private void UndoRemove_Click(object sender, RoutedEventArgs e)
    {
        var restored = Timer.UndoRemove();
        RenderJournal(true);
        if (restored == null) return;
        if (_filtered.Contains(restored))
        {
            RoundList.SelectedItem = restored;
            RoundList.ScrollIntoView(restored);
            RoundList.Focus(FocusState.Keyboard);
            ReviewMessage.Text = "已恢复该轮。";
        }
        else ReviewMessage.Text = "记录已恢复，当前筛选未包含该轮。";
    }

    private void DeleteReview_Click(object sender, RoutedEventArgs e)
    {
        Timer.ClearJournal();
        ResetCopyMode();
        GoalName.Text = Query.Text = "";
        RenderJournal(true);
        ReviewMessage.Text = "已清空回顾";
        ConfirmReview.Hide();
    }
    private void ResetStats_Click(object sender, RoutedEventArgs e)
    {
        ResetTotalsFlyout.Hide();
        Timer.ResetTotals();
        ReviewMessage.Text = "累计统计已归零，回顾保持不变。";
    }

    private void SavePlan_Click(object sender, RoutedEventArgs e)
    {
        PlanStatus.Visibility = Visibility.Visible;
        if (!ReadPlan(out var plan)) { PlanStatus.Text = "请填写整数时长和轮数。"; return; }
        try
        {
            App.SaveOptions(App.Options with
            {
                FocusWork = plan.Work,
                FocusCycles = plan.Rounds,
                FocusRest = plan.Rest
            });
            PlanStatus.Text = "已记住时长、轮数和休息时间，不保存任务名。";
        }
        catch { PlanStatus.Text = "无法保存，请检查设置目录的权限。"; }
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        UndoPreset.Visibility = Visibility.Collapsed;
        _previousPlan = null;
        ApplyPlan(new(App.Options.FocusWork, App.Options.FocusCycles, App.Options.FocusRest));
        PlanStatus.Visibility = Visibility.Visible;
        PlanStatus.Text = "已恢复默认计划";
    }

    private void Breakdown_Expanding(Expander sender, ExpanderExpandingEventArgs args) => RenderDistribution();

    private void RenderDistribution()
    {
        Distribution.Children.Clear();
        long total = _filtered.Sum(row => row.Milliseconds);
        if (total == 0) return;
        foreach (var group in FocusReview.Tasks(_filtered))
        {
            var title = group.Subject.Length == 0 ? "（无任务名）" : group.Subject;
            var label = $"{title}  ·  {group.Count} 轮  ·  {FocusReview.Elapsed(group.Milliseconds)}  ·  {(double)group.Milliseconds / total:P0}";
            Distribution.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
            var bar = new ProgressBar { Maximum = total, Value = group.Milliseconds };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar, label);
            Distribution.Children.Add(bar);
        }
    }

    private void RoundList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) UpdateReviewActions();
    }

    private void UpdateReviewActions()
    {
        bool selected = Timer.Journal && RoundList.SelectedItem is Entry;
        Reapply.IsEnabled = selected && !Timer.Active;
        RemoveRound.IsEnabled = selected;
        CopyReview.IsEnabled = _filtered.Length != 0;
        ResetStats.IsEnabled = Timer.CompletedRounds != 0;
        ClearReview.IsEnabled = Timer.Log.Count != 0 || Timer.CanUndoRemove || Timer.Subject.Length > 0;
        TaskBreakdown.IsEnabled = _filtered.Length != 0;
    }
}
