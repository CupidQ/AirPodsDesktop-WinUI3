using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage
{
    private void ShowReadings(bool found)
    {
        PowerHeading.Visibility = BatteryTiles.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
        SearchCard.Visibility = found ? Visibility.Collapsed : Visibility.Visible;
        if (!found)
        {
            SearchHeadline.Text = App.Core.IsScannerRunning ? "等待耳机广播" : "开始接收电量";
            SearchHint.Text = Advice.Text;
        }
        Signal.Visibility = RssiText.Visibility = found && !App.Options.NoSignal ? Visibility.Visible : Visibility.Collapsed;
        SetupLink.Visibility = !found && Studio.Catalog.Enabled("setup") ? Visibility.Visible : Visibility.Collapsed;
    }
}
