using AirPodsDesktop.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private void OpenMini()
    {
        MiniPanel.Visibility = Visibility.Visible;
        if (AppWindow.Presenter is OverlappedPresenter p) MiniPin.IsChecked = PinWindow.IsChecked = p.IsAlwaysOnTop;
        var scale = RootGrid.XamlRoot.RasterizationScale;
        AppWindow.ResizeClient(new SizeInt32((int)((App.Options.MiniSize switch { 1 => 332, 2 => 540, _ => 390 }) * scale), (int)(226 * scale)));
        MiniReadings();
        MotionFx.Arrive(MiniPanel, y: -8);
        MotionFx.Fade(BottomBar, .7f);
    }

    private void MiniReadings()
    {
        if (_restoreSize == null) return;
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
        MotionFx.Arrive(text, y: 4);
    }

    private void MiniPin_Click(object sender, RoutedEventArgs e)
    {
        PinWindow.IsChecked = MiniPin.IsChecked == true;
        Pin_Click(sender, e);
    }
}
