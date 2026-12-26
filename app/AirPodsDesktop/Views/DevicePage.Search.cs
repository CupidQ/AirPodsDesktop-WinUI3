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
            var prompt = ScanPrompt.For(App.Core.IsScannerRunning, App.Core.ScanStatus);
            StatusBadgeText.Text = prompt.Badge;
            SearchHeadline.Text = prompt.Headline;
            SearchHint.Text = prompt.Hint;
            SearchIcon.Glyph = prompt.Action switch
            {
                SearchAction.Start => "\uE768", SearchAction.Permissions => "\uE72E",
                SearchAction.None => "\uE7BA", _ => "\uE702"
            };
        }
        Signal.Visibility = RssiText.Visibility = found && !App.Options.NoSignal ? Visibility.Visible : Visibility.Collapsed;
        SetupLink.Visibility = !found && Studio.Catalog.Enabled("setup") ? Visibility.Visible : Visibility.Collapsed;
    }
}
