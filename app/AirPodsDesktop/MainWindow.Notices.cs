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
        if (minutes > 0) ClearNotices();
        if (ContentFrame.Content is Views.BatteryPage { ShowingQuiet: true } page) page.RefreshQuietStatus();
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

    private readonly NoticeQueue _notices = new();
    private Notice? _menuItem;
    private bool _noticeHover;
    private bool _noticeFocused;
    private long _hideNotice;

    private void Notify(NoticeKind kind, string title, string detail)
    {
        if (!Studio.Catalog.Enabled("notices")) return;
        var reason = QuietReason();
        if (reason != QuietHours.Reason.None && !(kind == NoticeKind.Focus && reason == QuietHours.Reason.Focusing)) return;
        _notices.Offer(new(kind, title, detail, Environment.TickCount64));
        PresentNext();
        UpdatePending();
    }

    private long _trayReady;

    private void PresentNext()
    {
        if (Environment.TickCount64 < _trayReady) return;
        if (QuietReason() is QuietHours.Reason.Scheduled or QuietHours.Reason.Manual)
        {
            ClearNotices();
            return;
        }
        if (QuietReason() == QuietHours.Reason.Focusing) _notices.OnlyTimer();
        if (_notices.Take(Environment.TickCount64) is not { } item) return;
        if ((_restoreBounds != null || !AppWindow.IsVisible || AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
            && _tray.Notify(item.Title, item.Detail))
        {
            _trayReady = Environment.TickCount64 + 5000;
            _notices.Dismiss();
            return;
        }
        NoticeTitle.Text = item.Title;
        OpenNotice.Text = item.Kind switch
        {
            NoticeKind.Focus => "查看专注计时",
            NoticeKind.Lost => "检查连接",
            _ => "查看电量与偏好"
        };
        NoticeDetail.Text = item.Detail;
        ToolTipService.SetToolTip(NoticeDetail, item.Detail);
        NoticeGlyph.Glyph = item.Kind switch
        {
            NoticeKind.LowBattery => "\uE850",
            NoticeKind.Charge => "\uE945",
            NoticeKind.Lid => "\uE7F6",
            NoticeKind.Lost => "\uE702",
            NoticeKind.Focus => "\uE916",
            _ => "\uE823"
        };
        BatteryNotice.Visibility = Visibility.Visible;
        MotionFx.Arrive(BatteryNotice, y: -6, alpha: .55f);
        MotionFx.Pop(NoticeBadge, 1.06f);
        UpdatePending();
        _hideNotice = App.Options.NoticeSeconds == 0 ? long.MaxValue :
            Environment.TickCount64 + App.Options.NoticeSeconds * 1000L;
    }

    private void ExpireNotice()
    {
        RefreshMute();
        if (ContentFrame.Content is Views.BatteryPage { ShowingQuiet: true } page) page.RefreshQuietStatus();
        if (!Studio.Catalog.Enabled("notices")) return;
        if (_alerts.RestDue(App.Options.BreakReminder && App.Core.IsScannerRunning && _stripInfo?.IsAnyInEar == true, Environment.TickCount64))
            Notify(NoticeKind.Break, "休息一下", "已连续佩戴约一小时，可以摘下耳机休息片刻。");
        if ((_notices.Current != null || _notices.Count > 0) &&
            QuietReason() is QuietHours.Reason.Manual or QuietHours.Reason.Scheduled)
        {
            ClearNotices();
            return;
        }
        if ((_notices.Current != null || _notices.Count > 0) && QuietReason() == QuietHours.Reason.Focusing)
        {
            int waiting = _notices.Count;
            _notices.OnlyTimer();
            if (waiting != _notices.Count) UpdatePending();
            if (_notices.Current == null) HideNotice();
        }
        if (BatteryNotice.Visibility == Visibility.Visible && !_noticeHover && !_noticeFocused && _menuItem == null &&
            Environment.TickCount64 >= _hideNotice) HideNotice();
        if (BatteryNotice.Visibility == Visibility.Collapsed && (_notices.Current != null || _notices.Count > 0))
        {
            _notices.Dismiss();
            PresentNext();
        }
    }

    private void ClearNotices()
    {
        _notices.Clear();
        HideNotice();
    }

    private void CancelNotice(NoticeKind kind)
    {
        if (_notices.Count == 0 && _notices.Current?.Kind != kind) return;
        int previous = _notices.Count;
        bool visible = _notices.Current?.Kind == kind;
        _notices.Cancel(kind);
        if (_notices.Count != previous) UpdatePending();
        if (visible) HideNotice();
    }

    private void HideNotice()
    {
        if (_menuItem != null) NoticeActions.Hide();
        _menuItem = null;
        BatteryNotice.Visibility = Visibility.Collapsed;
        _noticeHover = _noticeFocused = false;
        NoticeTitle.Text = NoticeDetail.Text = "";
        ToolTipService.SetToolTip(NoticeDetail, null);
    }

    private void CloseNotice_Click(object sender, RoutedEventArgs e)
    {
        HideNotice();
        _notices.Dismiss();
        PresentNext();
    }

    private void UpdatePending()
    {
        PendingNotices.Text = _notices.Count == 0 ? "" : $"+{_notices.Count}";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PendingNotices, $"另有 {_notices.Count} 条待处理提醒");
    }

    private void OpenNotice_Click(object sender, RoutedEventArgs e)
    {
        if (_notices.Current is not { } item) return;
        CloseNotice_Click(sender, e);
        if (item.Kind == NoticeKind.Focus) SelectPage("Focus");
        else if (item.Kind == NoticeKind.Lost) SelectPage("Device");
        else ShowPreferences(1);
    }

    private void ClearNotices_Click(object sender, RoutedEventArgs e) => ClearNotices();

    private void Notice_Entered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) => _noticeHover = true;

    private void Notice_Exited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        _noticeHover = false;
        AllowMoreReading();
    }

    private void Notice_GotFocus(object sender, RoutedEventArgs e) => _noticeFocused = true;
    private void Notice_LostFocus(object sender, RoutedEventArgs e)
    {
        _noticeFocused = false;
        AllowMoreReading();
    }

    private void AllowMoreReading() => _hideNotice = Math.Max(_hideNotice, Environment.TickCount64 + 3000);

    private void NoticeActions_Opened(object? sender, object e) => _menuItem = _notices.Current;
    private void NoticeActions_Closed(object? sender, object e)
    {
        _menuItem = null;
        AllowMoreReading();
    }

    private void Notice_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        NoticeBadge.Visibility = e.NewSize.Width < 430 ? Visibility.Collapsed : Visibility.Visible;
        PendingNotices.Visibility = e.NewSize.Width < 360 ? Visibility.Collapsed : Visibility.Visible;
        NoticeDetail.MaxLines = e.NewSize.Width < 400 ? 3 : 0;
    }
}
