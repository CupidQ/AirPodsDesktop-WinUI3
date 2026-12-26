using AirPodsDesktop.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private int _miniMode;
    private int? _nextMiniMode;
    private void OpenMini()
    {
        if (ContentFrame.Content is Views.PlayerPage player) player.SetPlayerVisible(false);
        if (ContentFrame.Content is Views.StylePage style) style.CancelThemePreview();
        UpdateCaptionInsets();
        if (_miniMode == 2 && !Studio.Catalog.Enabled("focus")) _miniMode = 0;
        MiniFocus.Visibility = _miniMode == 2 ? Visibility.Visible : Visibility.Collapsed;
        MiniMedia.Visibility = _miniMode == 3 ? Visibility.Visible : Visibility.Collapsed;
        MiniTitle.Text = MiniByline.Text = "";
        MiniPosition.Visibility = Visibility.Collapsed;
        _miniVersion++;
        if (_miniMode == 3) _ = RefreshMiniAsync();
        MiniPanel.Visibility = _miniMode == 1 ? Visibility.Collapsed : Visibility.Visible;
        MiniCells.Visibility = _miniMode == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (AppWindow.Presenter is OverlappedPresenter p) MiniPin.IsChecked = PinWindow.IsChecked = p.IsAlwaysOnTop;
        var scale = RootGrid.XamlRoot.RasterizationScale;
        AppWindow.ResizeClient(new SizeInt32((int)((App.Options.MiniSize switch { 1 => 332, 2 => 540, _ => 390 }) * scale), (int)(((_miniMode == 1 ? 96 : 226) + (_customTitle ? 34 : 0)) * scale)));
        MiniReadings();
        if (!App.Options.StaticMini)
        {
            MotionFx.Arrive(MiniPanel, y: -8);
            MotionFx.Fade(BottomBar, .7f);
        }
    }

    private void MiniReadings()
    {
        if (_restoreSize == null) return;
        if (_miniMode == 3) { MiniHeading.Text = "正在播放"; return; }
        if (_miniMode == 2) { MiniFocusTick(); return; }
        MiniHeading.Text = _stripInfo is not { } info ? App.Core.IsScannerRunning ? "正在寻找耳机" : "扫描已暂停"
            : info.IsBothInEar ? "双耳佩戴中" : info.Left.IsInEar ? "左耳佩戴中" : info.Right.IsInEar ? "右耳佩戴中"
            : info.Case.IsLidOpened ? "充电盒已打开" : "电量速览";
        ChangeReading(MiniLeft, _stripInfo?.Left.Display ?? "—");
        ChangeReading(MiniRight, _stripInfo?.Right.Display ?? "—");
        ChangeReading(MiniCase, _stripInfo?.Case.Display ?? "—");
    }

    private static void ChangeReading(TextBlock text, string next)
    {
        if (text.Text == next) return;
        text.Text = next;
        if (!App.Options.StaticBattery) MotionFx.Arrive(text, y: 4);
    }

    private void MiniPin_Click(object sender, RoutedEventArgs e)
    {
        PinWindow.IsChecked = MiniPin.IsChecked == true;
        Pin_Click(sender, e);
    }

    private void MiniView_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string id } || !int.TryParse(id, out var mode)) return;
        _miniMode = mode;
        if (_restoreSize == null) { _nextMiniMode = mode; ToggleMini(); }
        else OpenMini();
    }

    private void MiniFocusTick()
    {
        if (_restoreSize == null || _miniMode != 2) return;
        var timer = App.Timer;
        MiniHold.Content = !timer.Active ? "前往专注" : timer.Paused ? "继续计时" : "暂停计时";
        MiniHeading.Text = timer.Active ? $"{(timer.Resting ? "休息" : "专注")}  {timer.Round} / {timer.Rounds}" : "专注聆听";
        MiniClock.Text = !timer.Active ? "暂无计时" : (timer.Paused ? "暂停  " : timer.Waiting ? "等待  " : "") + timer.Clock;
        MiniProgress.Value = timer.Duration == 0 ? 0 : (timer.Duration - timer.Left) * 100d / timer.Duration;
    }

    private void MiniHold_Click(object sender, RoutedEventArgs e)
    {
        if (App.Timer.Active) App.Timer.Pause(Environment.TickCount64);
        else SelectPage("Focus");
    }

    private bool _miniBusy;
    private int _miniVersion;
    private async Task RefreshMiniAsync()
    {
        if (_miniBusy || _restoreSize == null || _miniMode != 3 || !AppWindow.IsVisible ||
            AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized }) return;
        if (!App.Media.ShowByDefault)
        {
            MiniPosition.Visibility = Visibility.Collapsed;
            MiniTitle.Text = "媒体信息已隐藏";
            MiniByline.Text = "仍可在下方控制播放";
            return;
        }
        _miniBusy = true;
        var revision = _miniVersion;
        int privacy = App.Media.Version;
        bool Valid() => revision == _miniVersion && App.Media.CanShow(privacy) && _restoreSize.HasValue &&
            _miniMode == 3 && AppWindow.IsVisible &&
            AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        try
        {
            var progress = await App.Playback.ProgressAsync();
            if (!Valid()) return;
            MiniPosition.Visibility = progress.Duration > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
            MiniPosition.Value = progress.Duration > TimeSpan.Zero ? Math.Clamp(progress.Position / progress.Duration * 100, 0, 100) : 0;
            var media = await App.Playback.DescribeAsync();
            if (!Valid()) return;
            ChangeReading(MiniTitle, media.Title);
            ChangeReading(MiniByline, media.Artist);
        }
        finally { _miniBusy = false; }
    }

    private void Dock_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: string corner }) return;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var gap = (int)(RootGrid.XamlRoot.RasterizationScale * 16);
        var x = corner.StartsWith('R') ? area.X + area.Width - AppWindow.Size.Width - gap : area.X + gap;
        var y = corner.EndsWith('B') ? area.Y + area.Height - AppWindow.Size.Height - gap : area.Y + gap;
        AppWindow.Move(new PointInt32(Math.Max(area.X, x), Math.Max(area.Y, y)));
    }

    private void MiniTransport_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && Enum.TryParse<PlayerCommand>(item.Tag?.ToString(), out var command))
            _ = App.Playback.SendAsync(command);
    }

    private void CycleMini_Click(object sender, RoutedEventArgs e) => CycleMini();

    private void CycleMini()
    {
        if (_restoreSize == null) return;
        _miniMode = _miniMode switch { 0 when Studio.Catalog.Enabled("focus") => 2, 0 or 2 => 3, _ => 0 };
        OpenMini();
    }

    private void HideMiniTrack_Click(object sender, RoutedEventArgs e)
    {
        _miniMode = 0;
        OpenMini();
    }

    private void MiniVolume_Click(object sender, RoutedEventArgs e) =>
        DispatcherQueue.TryEnqueue(OpenVolume);
}
