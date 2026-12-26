using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage
{

    private static void DrawMeter(Ellipse meter, ProgressRing system, int percent, string label, bool charging)
    {
        var value = Math.Clamp(percent, 0, 100);
        if (App.Options.NativeMeter)
        {
            meter.Visibility = Visibility.Collapsed;
            system.Visibility = Visibility.Visible;
            return;
        }
        system.Visibility = Visibility.Collapsed;
        meter.Visibility = value == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (value <= 0) return;
        if (charging) MotionFx.Fade(meter, .6f);
        meter.Stroke = (Brush)Application.Current.Resources[charging || value == 100 ? "PowerOkBrush" : value <= 20 ? "PowerLowBrush" : "BrandBrush"];
        const double circumference = Math.PI * 86 / 6;
        var length = circumference * value / 100d;
        // Round caps project half a stroke beyond each end of an open dash.
        meter.StrokeDashArray = value == 100 ? new DoubleCollection() :
            new DoubleCollection { Math.Max(.01, length - 1), circumference + 1 };
        meter.StrokeDashOffset = value == 100 ? 0 : -.5;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(meter, $"{label}电量 {value}%");
    }
}
