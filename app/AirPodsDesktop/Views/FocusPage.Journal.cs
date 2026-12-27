using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Entry = AirPodsDesktop.Services.ListeningTimer.Entry;

namespace AirPodsDesktop.Views;

public sealed partial class FocusPage
{
    private Entry? _newest;
    private Entry[] _filtered = [];
    private long _minute;
    private void RenderJournal(bool force = false)
    {
        Review.Visibility = Timer.Journal ? Visibility.Visible : Visibility.Collapsed;
        if (!Timer.Journal || (!force && _minute == DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 && _newest == Timer.Log.LastOrDefault())) return;
        _minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
        _newest = Timer.Log.LastOrDefault();
        IEnumerable<Entry> entries = Timer.Log.Reverse();
        entries = entries.Where(r => r.Subject.Contains(Query.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        var now = DateTimeOffset.Now;
        entries = Period.SelectedIndex switch
        {
            1 => entries.Where(r => r.End.LocalDateTime.Date == now.LocalDateTime.Date),
            2 => entries.Where(r => r.End >= now.AddHours(-1)),
            _ => entries
        };
        entries = SortRounds.SelectedIndex switch
        {
            1 => entries.OrderByDescending(r => r.Milliseconds),
            2 => entries.OrderBy(r => r.Subject),
            _ => entries
        };
        if (ContinuousOnly.IsChecked == true) entries = entries.Where(r => r.Interruptions == 0);
        var selected = RoundList.SelectedItem;
        RoundList.ItemsSource = _filtered = entries.ToArray();
        if (selected is Entry row && _filtered.Contains(row)) RoundList.SelectedItem = selected;
        var total = _filtered.Sum(r => r.Milliseconds) / 60_000d;
        var goal = Target.Value > 0 ? Target.Value : 120;
        TargetProgress.Value = Math.Min(100, total * 100 / goal);
        TargetStatus.Text = total >= goal ? "已达成目标" : $"还差 {goal - total:0.#} 分钟";
        Distribution.Children.Clear();
        foreach (var group in _filtered.GroupBy(r => r.Subject).OrderByDescending(g => g.Sum(r => r.Milliseconds)))
        {
            var minutes = group.Sum(r => r.Milliseconds) / 60_000d;
            var label = $"{(group.Key.Length == 0 ? "未命名" : group.Key)} · {minutes:0.#} 分钟";
            Distribution.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
            var bar = new ProgressBar { Maximum = total, Value = minutes };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(bar, label);
            Distribution.Children.Add(bar);
        }
        Summary.Text = _filtered.Length == 0 ? "没有符合条件的专注记录" : $"{_filtered.Length} 轮 · 合计 {total:0.#} 分钟 · 平均 {total / _filtered.Length:0.#} 分钟";
    }
    private void Query_Changed(object sender, TextChangedEventArgs e) { if (IsLoaded) RenderJournal(true); }
    private void Review_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded) RenderJournal(true); }
    private void Continuous_Click(object sender, RoutedEventArgs e) => RenderJournal(true);
    private void Target_Changed(NumberBox sender, NumberBoxValueChangedEventArgs args) { if (IsLoaded) RenderJournal(true); }

    private void Reapply_Click(object sender, RoutedEventArgs e)
    {
        if (RoundList.SelectedItem is not Entry row) { ReviewMessage.Text = "请先选择一轮"; return; }
        Minutes.Value = Math.Clamp(Math.Round(row.Milliseconds / 60_000d), 1, 180);
        Cycles.Value = 1;
        GoalName.Text = row.Subject;
        ReviewMessage.Text = "已填入时长及任务名，点击开始即可复用。";
        Launch.Focus(FocusState.Keyboard);
    }

    private void CopyReview_Click(object sender, RoutedEventArgs e)
    {
        if (_filtered.Length == 0) { ReviewMessage.Text = "暂无记录可复制"; return; }
        try
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(Summary.Text + Environment.NewLine + string.Join(Environment.NewLine, _filtered.Select(row => (Anonymous.IsChecked == true ? row with { Subject = "" } : row).ToString())));
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            ReviewMessage.Text = "已复制当前筛选的回顾";
        }
        catch { ReviewMessage.Text = "无法访问剪贴板"; }
    }

    private void RemoveRound_Click(object sender, RoutedEventArgs e)
    {
        if (RoundList.SelectedItem is not Entry row) { ReviewMessage.Text = "请先选择一轮"; return; }
        Timer.Remove(row);
        RenderJournal(true);
        ReviewMessage.Text = "已移除该项，累计计时保持不变。";
    }

    private void DeleteReview_Click(object sender, RoutedEventArgs e)
    {
        Timer.Record(false);
        Timer.Record(Studio.Catalog.Enabled("journal") && Studio.Catalog.Enabled("focus"));
        GoalName.Text = Query.Text = "";
        RenderJournal(true);
        ReviewMessage.Text = "已清空回顾";
        ConfirmReview.Hide();
    }
    private void ResetStats_Click(object sender, RoutedEventArgs e) => Timer.ResetTotals();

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
}
