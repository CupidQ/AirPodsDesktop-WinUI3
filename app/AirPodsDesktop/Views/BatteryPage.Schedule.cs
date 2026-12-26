using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage
{
    internal void ShowQuietState()
    {
        if (_loading)
        {
            QuietPattern.SelectedIndex = App.Options.QuietDays switch { 127 => 0, 62 => 1, 65 => 2, _ => 3 };
            QuietStart.Time = TimeSpan.FromMinutes(App.Options.QuietFrom);
            QuietEnd.Time = TimeSpan.FromMinutes(App.Options.QuietUntil);
        }
        ScheduleEditor.Visibility = App.Options.QuietNight ? Visibility.Visible : Visibility.Collapsed;
        QuietDescription.Text = QuietHours.Description(App.Options);
        if (App.MainWindow is not MainWindow window) return;
        QuietState.Text = !Studio.Catalog.Enabled("notices") ? "通知组件已关闭" : window.QuietReason() switch
        {
            QuietHours.Reason.Manual => $"临时免打扰还剩 {Math.Ceiling(App.Quiet.Remaining(Environment.TickCount64).TotalMinutes)} 分钟",
            QuietHours.Reason.Scheduled => "位于定时免打扰时段",
            QuietHours.Reason.Focusing => "专注中，暂停常规提醒",
            _ => "当前允许通知"
        };
    }

    private void QuietTime_Changed(object? sender, TimePickerValueChangedEventArgs args)
    {
        if (_loading) return;
        var p = App.Options;
        int value = (int)args.NewTime.TotalMinutes;
        if (value is < 0 or >= 1440 || value % 15 != 0) return;
        var next = sender == QuietStart ? p with { QuietFrom = value } : p with { QuietUntil = value };
        if (next != p) SaveDesktop(next);
    }

    private void QuietPattern_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        int days = QuietPattern.SelectedIndex switch { 0 => 127, 1 => 62, 2 => 65, _ => App.Options.QuietDays };
        if (days != App.Options.QuietDays) SaveDesktop(App.Options with { QuietDays = days });
    }
}
