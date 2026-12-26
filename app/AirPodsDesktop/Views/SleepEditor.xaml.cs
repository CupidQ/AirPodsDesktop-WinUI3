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
        if (Schedule.IsEnabled) Selected?.Invoke((int)Minutes.Value, false);
    }
}
