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
}
