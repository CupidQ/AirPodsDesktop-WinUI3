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
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = pending.Title,
                Content = new ScrollViewer
                {
                    MaxHeight = 320,
                    Content = new TextBlock { Text = pending.Summary, TextWrapping = TextWrapping.Wrap }
                },
                PrimaryButtonText = pending.Repair ? "备份并修复" : "载入设置",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Close
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary || !IsLoaded) return;
            var confirmed = pending;
            pending = null;
            App.Core.ApplyPreview(confirmed);
            DeviceFileStatus.Text = confirmed.Repair ? "修复完成，原件已保存为 settings.*.invalid。" :
                "已重新载入设备设置。";
            MotionFx.Fade(DeviceFileStatus);
        }
        catch (Exception error) { if (IsLoaded) DeviceFileStatus.Text = error.Message; }
        finally
        {
            if (pending != null) Native.apd_decide_settings(pending.Token, 0);
            CheckDeviceFile.IsEnabled = true;
        }
    }

    private void FileAvailability() => ShowDeviceFile(App.Core.SettingsIssue);

    internal void OpenDeviceFile()
    {
        SelectArea(3);
        DeviceSettings.IsExpanded = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!IsLoaded || _selected != 3) return;
            CheckDeviceFile.Focus(FocusState.Keyboard);
            DeviceSettings.StartBringIntoView();
        });
    }
}
