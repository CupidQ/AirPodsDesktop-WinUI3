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
        var date = store.RecoveryDate;
        RestoreDate.Text = date.HasValue ? $"上次备份  ·  {date:g}" : "尚未创建恢复点";
        DeleteRestore.IsEnabled = date.HasValue;
        SaveRestore.IsEnabled = store.Status == PreferenceStore.State.Ready;
        UseRestore.IsEnabled = date.HasValue && store.Status is PreferenceStore.State.Ready or PreferenceStore.State.Invalid;
        RepairSettings.Visibility = store.Status == PreferenceStore.State.Invalid ? Visibility.Visible : Visibility.Collapsed;
        if (store.Status != PreferenceStore.State.Ready) Recovery.IsExpanded = true;
    }

    private async Task<bool> ConfirmSettings(string title, string details)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = title,
            Content = new ScrollViewer
            {
                MaxHeight = 320,
                Content = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap }
            },
            PrimaryButtonText = "继续", CloseButtonText = "取消", DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private void SettingsLoaded()
    {
        ShowSettingsStatus();
        RevertProfile.Visibility = Visibility.Collapsed;
        _beforeEdit = null;
        _removed = null;
        Revert.Visibility = Visibility.Collapsed;
        FilterProfiles.Text = "";
        PresetName.Text = "";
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

    private static string Summary(DesktopPreferences value)
    {
        var changes = Studio.Catalog.Modules.Select(m => Studio.ModulePolicy.Describe(m.Id, m.Name,
            App.Options.DisabledModules, value.DisabledModules)).Where(line => line != null);
        string media = value.ConcealTracks ? "隐藏曲目" : "允许显示曲目";
        string cover = value.NoCovers ? "关闭封面" : "允许加载封面";
        return $"含 {value.Profiles.Length} 套布局、{value.PinnedTools.Length} 项收藏。{media}，{cover}。\n" +
            "将替换当前桌面设置。关闭专注或回顾会结束计时或清空回顾。\n\n" + string.Join("\n", changes);
    }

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

    private async void SaveRestore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (App.Preferences.RecoveryDate.HasValue &&
                !await ConfirmSettings("覆盖上次恢复点？", "替换后只保留本次保存的设置。")) return;
            if (!IsLoaded) return;
            App.Preferences.CreateRecovery(App.Options);
            ShowSettingsStatus();
            SettingsStatus.Text = "已在本机保存恢复点。";
        }
        catch (Exception ex) { SettingsStatus.Text = ex.Message; }
    }

    private async void DeleteRestore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!await ConfirmSettings("删除恢复点？", "删除后不能恢复。当前设置不受影响。") || !IsLoaded) return;
            App.Preferences.RemoveRecovery();
            ShowSettingsStatus();
        }
        catch (Exception ex) { SettingsStatus.Text = ex.Message; }
    }

    private async void UseRestore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var value = App.Preferences.ReadRecovery();
            bool repair = App.Preferences.Status == PreferenceStore.State.Invalid;
            var description = (repair ? "损坏的文件会保留为 .invalid。\n" : "") + Summary(value);
            if (!await ConfirmSettings("使用本地恢复点？", description) || !IsLoaded) return;
            if (repair) App.ApplyPreferences(App.Preferences.ResetCorruptFile(value));
            else App.SaveOptions(value);
            SettingsLoaded();
            SettingsStatus.Text = "桌面设置已恢复，启动选项在下次打开时生效。";
        }
        catch (Exception ex) { SettingsStatus.Text = "无法恢复。 " + ex.Message; }
    }
}
