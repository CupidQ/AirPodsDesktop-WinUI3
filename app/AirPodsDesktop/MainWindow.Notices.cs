using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && int.TryParse(item.Tag as string, out int minutes)) MuteFor(minutes);
    }

    internal void MuteFor(int minutes)
    {
        App.Quiet.Snooze(minutes, Environment.TickCount64);
        RefreshMute();
        if (minutes > 0) BatteryNotice.IsOpen = false;
    }

    private int _muteMinutes;
    private void RefreshMute()
    {
        int minutes = (int)Math.Ceiling(App.Quiet.Remaining(Environment.TickCount64).TotalMinutes);
        if (minutes == _muteMinutes) return;
        _muteMinutes = minutes;
        CancelMute.IsEnabled = minutes > 0;
        MuteNotices.Text = minutes == 0 ? "临时免打扰" : $"临时免打扰 · 剩 {minutes} 分钟";
    }

    internal QuietHours.Reason QuietReason() => App.Quiet.Check(App.Options, DateTime.Now, Environment.TickCount64,
        App.Timer.Active && !App.Timer.Resting && !App.Timer.Paused && !App.Timer.Waiting);
}
