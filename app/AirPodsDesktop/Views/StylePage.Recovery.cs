using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{
    private void ShowSettingsStatus()
    {
        var store = App.Preferences;
        SettingsStatus.Text = store.Message;
        RepairSettings.Visibility = store.Status == PreferenceStore.State.Invalid ? Visibility.Visible : Visibility.Collapsed;
        if (store.Status != PreferenceStore.State.Ready) Recovery.IsExpanded = true;
    }

    private async Task<bool> ConfirmSettings(string title, string details)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = title,
            Content = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "继续", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private void SettingsLoaded()
    {
        ShowSettingsStatus();
        LoadProfiles();
        Build();
        Problem.IsOpen = false;
    }

    private async void ReloadSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var disk = PreferenceStore.ForDesktop();
            var value = disk.Load();
            if (disk.Status != PreferenceStore.State.Ready) { SettingsStatus.Text = disk.Message; return; }
            if (!await ConfirmSettings("重新载入本地设置？", Summary(value)) || !IsLoaded) return;
            App.ApplyPreferences(value, disk);
            SettingsLoaded();
        }
        catch (Exception ex) { SettingsStatus.Text = ex.Message; }
    }

    private static string Summary(DesktopPreferences value) =>
        $"含 {value.Profiles.Length} 套布局、{value.PinnedTools.Length} 项收藏，停用 {value.DisabledModules.Length} 个组件。" +
        "将替换当前桌面设置，包括隐私、播放和提醒。停用专注或回顾会结束计时或清空记录。";

    private async void RepairSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            const string details = "原文件会在同一目录保留为 .invalid。重置后默认开启会话记录和媒体信息，窗口、提醒与组件恢复默认。耳机绑定不变。";
            if (!await ConfirmSettings("重置损坏的桌面设置？", details) || !IsLoaded) return;
            App.ApplyPreferences(App.Preferences.ResetCorruptFile());
            SettingsLoaded();
        }
        catch (Exception ex) { SettingsStatus.Text = ex.Message; }
    }
}
