using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage
{

    private void ShowDeviceFile(int issue)
    {
        DeviceFileStatus.Text = issue == 0 ? "当前设备设置可用。" : CoreSettings.Message(issue);
        if (issue != 0 && _selected == 3) DeviceSettings.IsExpanded = true;
    }

    private async void ReadDeviceFile_Click(object sender, RoutedEventArgs e)
    {
        SettingsPreview? pending = null;
        CheckDeviceFile.IsEnabled = false;
        try
        {
            pending = await Task.Run(Native.PreviewSettings);
            if (!IsLoaded) return;
            DeviceFileStatus.Text = pending.Summary;
        }
        catch (Exception error) { if (IsLoaded) DeviceFileStatus.Text = error.Message; }
        finally
        {
            if (pending != null) Native.apd_decide_settings(pending.Token, 0);
            CheckDeviceFile.IsEnabled = true;
        }
    }
}
