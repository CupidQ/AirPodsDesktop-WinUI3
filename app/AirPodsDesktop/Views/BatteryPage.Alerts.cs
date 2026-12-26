using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage
{
    private void ShowAlertOptions()
    {
        var limits = BatteryAlerts.Limits(App.Options);
        static string Text(int value) => value == 0 ? "关闭" : $"{value}%";
        LimitsText.Text = $"左耳 {Text(limits.Left)}   ·   右耳 {Text(limits.Right)}   ·   盒 {Text(limits.Case)}";
    }
}
