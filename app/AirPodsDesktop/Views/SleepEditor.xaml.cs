using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class SleepEditor : UserControl
{
    internal event Action<int, bool>? Selected;

    public SleepEditor()
    {
        InitializeComponent();
        Minutes.Value = 30;
    }

    private void Minutes_Changed(NumberBox sender, NumberBoxValueChangedEventArgs e)
    {
        if (Schedule == null) return;
        double value = sender.Value;
        Schedule.IsEnabled = value is >= 1 and <= SleepPlan.MaxMinutes && value == Math.Truncate(value);
        Until.Text = Schedule.IsEnabled ? $"预计 {DateTimeOffset.Now.AddMinutes(value):HH:mm} 暂停" : "请填写 1 至 180 的整数。";
    }

    private void Schedule_Click(object sender, RoutedEventArgs e)
    {
        if (Schedule.IsEnabled) Selected?.Invoke((int)Minutes.Value, Follow.IsChecked == true);
    }

    private void Follow_Click(object sender, RoutedEventArgs e) =>
        Scope.Text = Follow.IsChecked == true ? "到时暂停 Windows 选中的播放器，即使它是另一个应用。" :
            "只暂停设置时的播放器。切换播放源后，其他应用不会受到影响。";

    internal void LoadPlan(SleepPlan? plan)
    {
        if (plan == null) return;
        Follow.IsChecked = plan.Target == null;
        Follow_Click(this, new RoutedEventArgs());
        Minutes.Value = Math.Clamp(Math.Ceiling(plan.Remaining(Environment.TickCount64).TotalMinutes), 1, SleepPlan.MaxMinutes);
        Clear.Visibility = Visibility.Visible;
        Schedule.Content = "从现在重新计时";
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => Selected?.Invoke(0, false);
}
