using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private SleepPlan? _sleep;
    private int _sleepGeneration;
    private bool _sleepPending;

    private void Sleep_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag } && int.TryParse(tag, out int minutes))
            _ = SetSleepAsync(minutes);
    }

    private async Task SetSleepAsync(int minutes, bool follow = false)
    {
        int revision = ++_sleepGeneration;
        var previous = _sleep;
        _sleep = null;
        _sleepPending = minutes > 0 && !follow;
        UpdateSleepControls();
        if (minutes <= 0) return;
        object? target = follow ? null : await App.Playback.CaptureTargetAsync();
        if (revision != _sleepGeneration || _exiting) return;
        _sleepPending = false;
        if (!follow && target == null)
        {
            if (previous?.Deadline > Environment.TickCount64) _sleep = previous;
            ShowSettingsError(_sleep != null ? "无法锁定当前播放源。已保留原定时。" :
                "请先开始播放，或在自定义定时中选择跟随系统播放源。");
        }
        else _sleep = SleepPlan.Start(minutes, Environment.TickCount64, target);
        UpdateSleepControls();
    }

    private int? _sleepDue;
    private void UpdateSleepControls()
    {
        long now = Environment.TickCount64;
        string clock = _sleep?.Clock(now) ?? "";
        if (SleepStatus.Text != clock) SleepStatus.Text = clock;
        SleepMenu.Text = _sleep != null ? $"定时停止播放   ·   {clock}" :
            _sleepPending ? "正在确认播放源…" : "定时停止播放";
        var due = _sleep is { } active ? DateTimeOffset.Now.Add(active.Remaining(now)) : (DateTimeOffset?)null;
        if (_sleepDue != (int?)due?.TimeOfDay.TotalMinutes)
        {
            _sleepDue = (int?)due?.TimeOfDay.TotalMinutes;
            string help = due.HasValue ? $"预计在 {due:HH:mm} 暂停，点击调整" : "";
            ToolTipService.SetToolTip(SleepBadge, due.HasValue ? help : null);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(SleepBadge, help);
        }
        CancelSleep.IsEnabled = _sleepPending || _sleep != null;
        SleepDetails.Text = _sleep is { Target: null } ? "到时暂停系统播放源" : "仅暂停当前播放源";
        SleepExtend.Visibility = SleepShorten.Visibility = Show(_sleep != null);
        SleepExtend.IsEnabled = _sleep?.Remaining(now).TotalMinutes <= SleepPlan.MaxMinutes - 5;
        SleepShorten.IsEnabled = _sleep?.Remaining(now).TotalMinutes > 5;
        UpdateTracks(RootGrid.ActualWidth);
    }

    private async void CheckSleep()
    {
        if (_sleep is not { } plan) return;
        long now = Environment.TickCount64;
        if (now < plan.Deadline)
        {
            if (AppWindow.IsVisible && AppWindow.Presenter is not Microsoft.UI.Windowing.OverlappedPresenter
                { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized })
                UpdateSleepControls();
            return;
        }
        _sleep = null;
        int revision = _sleepGeneration;
        bool Valid() => revision == _sleepGeneration && !_exiting;
        UpdateSleepControls();
        string message = await App.Playback.CompleteSleepAsync(plan, now, Valid);
        if (Valid() && message.Length > 0) ShowSettingsError(message);
    }

    private void AdjustSleep_Click(object sender, RoutedEventArgs e)
    {
        if (_sleep == null || sender is not FrameworkElement { Tag: string tag } || !int.TryParse(tag, out int n)) return;
        _sleep = _sleep.Adjust(n, Environment.TickCount64);
        UpdateSleepControls();
    }

    private void CustomSleep_Click(object sender, RoutedEventArgs e) =>
        DispatcherQueue.TryEnqueue(OpenSleepEditor);

    private Flyout? _sleepEditor;
    private void OpenSleepEditor()
    {
        if (_exiting || !RootGrid.IsLoaded || _sleepEditor?.IsOpen == true) return;
        if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot)
            .Any(p => p.Child is ContentDialog)) return;
        if (_restoreBounds.HasValue && RootGrid.ActualHeight < 200)
        {
            ToggleMini();
            DispatcherQueue.TryEnqueue(OpenSleepEditor);
            return;
        }
        var editor = new Views.SleepEditor();
        editor.LoadPlan(_sleep);
        var panel = new Flyout
        {
            Content = new ScrollViewer
            {
                Content = editor,
                MaxHeight = Math.Max(90, RootGrid.ActualHeight - 72)
            }
        };
        editor.Selected += (minutes, follow) =>
        {
            panel.Hide();
            _ = SetSleepAsync(minutes, follow);
        };
        _sleepEditor = panel;
        panel.Closed += (_, _) =>
        {
            if (ReferenceEquals(_sleepEditor, panel)) _sleepEditor = null;
        };
        panel.ShowAt(SleepBadge.Visibility == Visibility.Visible ? SleepBadge : MoreButton);
    }
}
