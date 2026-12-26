using AirPodsDesktop.Services;
using Microsoft.UI.Windowing;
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
        if (ContentFrame.Content is Views.BatteryPage page) page.RefreshQuietStatus();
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

    private long _hideNotice;
    private void Notify(string title, string detail, bool timerBoundary = false)
    {
        if (!Studio.Catalog.Enabled("notices")) return;
        var reason = QuietReason();
        if (reason != QuietHours.Reason.None && !(timerBoundary && reason == QuietHours.Reason.Focusing)) return;
        if ((!AppWindow.IsVisible || AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
            && _tray.Notify(title, detail)) return;
        BatteryNotice.Title = title;
        BatteryNotice.Message = detail;
        BatteryNotice.IsOpen = true;
        _hideNotice = Environment.TickCount64 + 8000;
    }

    private void ExpireNotice()
    {
        RefreshMute();
        if (ContentFrame.Content is Views.BatteryPage page) page.RefreshQuietStatus();
        if (!Studio.Catalog.Enabled("notices")) { BatteryNotice.IsOpen = false; return; }
        if (_alerts.RestDue(App.Options.BreakReminder && App.Core.IsScannerRunning && _stripInfo?.IsAnyInEar == true, Environment.TickCount64))
            Notify("休息一下", "已连续佩戴约一小时，可以摘下耳机休息片刻。");
        if (BatteryNotice.IsOpen && (Environment.TickCount64 >= _hideNotice ||
            QuietReason() is QuietHours.Reason.Scheduled or QuietHours.Reason.Manual)) BatteryNotice.IsOpen = false;
    }
}
