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
        var scale = RootGrid.XamlRoot.RasterizationScale;
        AppWindow.ResizeClient(new SizeInt32((int)((App.Options.MiniSize switch { 1 => 332, 2 => 540, _ => 390 }) * scale), (int)(226 * scale)));
        MiniReadings();
        MotionFx.Arrive(MiniPanel, y: -8);
        MotionFx.Fade(BottomBar, .7f);
    }

    private void MiniReadings()
    {
        if (_restoreSize == null) return;
        MiniLeft.Text = _stripInfo?.Left.Display ?? "—";
        MiniRight.Text = _stripInfo?.Right.Display ?? "—";
        MiniCase.Text = _stripInfo?.Case.Display ?? "—";
    }
}
