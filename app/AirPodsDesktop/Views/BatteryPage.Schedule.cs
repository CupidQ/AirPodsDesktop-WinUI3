using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage
{
    private static readonly int[] NoticeDurations = [5, 8, 15, 30, 0];

    private void Length_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && NoticeLength.SelectedIndex >= 0)
            SaveDesktop(App.Options with { NoticeSeconds = NoticeDurations[NoticeLength.SelectedIndex] });
    }

    internal void ShowQuietState()
    {
        for (int i = 0; i < CustomDays.Children.Count; i++)
            ((CheckBox)CustomDays.Children[i]).IsChecked = (App.Options.QuietDays & (1 << ((i + 1) % 7))) != 0;
        if (_loading)
        {
            QuietPattern.SelectedIndex = App.Options.QuietDays switch { 127 => 0, 62 => 1, 65 => 2, _ => 3 };
            NoticeLength.SelectedIndex = Array.IndexOf(NoticeDurations, App.Options.NoticeSeconds);
            QuietStart.Time = TimeSpan.FromMinutes(App.Options.QuietFrom);
            QuietEnd.Time = TimeSpan.FromMinutes(App.Options.QuietUntil);
        }
        ScheduleEditor.Visibility = App.Options.QuietNight ? Visibility.Visible : Visibility.Collapsed;
        CustomDays.Visibility = QuietPattern.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        QuietDescription.Text = QuietHours.Description(App.Options);
        _lastQuiet = null;
        RefreshQuietStatus();
    }

    private (QuietHours.Reason Reason, int Minutes, bool Enabled, DateTime Minute)? _lastQuiet;

    internal void RefreshQuietStatus()
    {
        if (App.MainWindow is not MainWindow window) return;
        int minutes = (int)Math.Ceiling(App.Quiet.Remaining(Environment.TickCount64).TotalMinutes);
        var reason = window.QuietReason();
        bool enabled = Studio.Catalog.Enabled("notices");
        var now = DateTime.Now;
        var minute = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
        if (_lastQuiet == (reason, minutes, enabled, minute)) return;
        _lastQuiet = (reason, minutes, enabled, minute);
        NextChange.Visibility = App.Options.QuietNight && enabled ? Visibility.Visible : Visibility.Collapsed;
        var next = QuietHours.NextChange(App.Options, now);
        string action = QuietHours.Scheduled(App.Options, now) ? "结束" : "开始";
        NextChange.Text = next.HasValue ? $"计划{action}  ·  {next.Value:MM/dd HH:mm}" : "排程覆盖整周，通知将持续静音";
        StopMute.Visibility = minutes > 0 ? Visibility.Visible : Visibility.Collapsed;
        QuietState.Text = !enabled ? "通知组件已关闭" : reason switch
        {
            QuietHours.Reason.Manual => $"临时免打扰还剩 {minutes} 分钟",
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
        var next = sender is TimePicker picker && picker == QuietStart ? p with { QuietFrom = value } : p with { QuietUntil = value };
        if (next != p) SaveDesktop(next);
    }

    private void QuietPattern_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        CustomDays.Visibility = QuietPattern.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
        int days = QuietPattern.SelectedIndex switch { 0 => 127, 1 => 62, 2 => 65, _ => App.Options.QuietDays };
        if (days != App.Options.QuietDays) SaveDesktop(App.Options with { QuietDays = days });
    }

    private void SetupDays()
    {
        for (int i = 1; i <= 7; i++)
        {
            int bit = 1 << (i % 7);
            var day = new CheckBox { Content = "周" + "日一二三四五六"[i % 7] };
            day.Click += (_, _) =>
            {
                int mask = day.IsChecked == true ? App.Options.QuietDays | bit : App.Options.QuietDays & ~bit;
                if (mask == 0)
                {
                    day.IsChecked = true;
                    QuietDescription.Text = "至少保留一天，或在上方关闭定时免打扰。";
                    return;
                }
                SaveDesktop(App.Options with { QuietDays = mask });
            };
            CustomDays.Children.Add(day);
        }
    }

    private void StopMute_Click(object sender, RoutedEventArgs e) =>
        (App.MainWindow as MainWindow)?.MuteFor(0);

    private void DefaultQuiet_Click(object sender, RoutedEventArgs e)
    {
        SaveDesktop(App.Options with { QuietFrom = 1320, QuietUntil = 480, QuietDays = 127 });
        LoadSettings();
    }
}
