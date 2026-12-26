using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{

    private AppearanceProfile? SelectedProfile => PresetBox.SelectedItem as AppearanceProfile;

    private void LoadProfiles(string? active = null)
    {
        Presets.Visibility = Studio.Catalog.Enabled("profiles") ? Visibility.Visible : Visibility.Collapsed;
        var profiles = App.Options.Profiles;
        PresetBox.ItemsSource = profiles;
        PresetBox.SelectedItem = profiles.FirstOrDefault(p => p.Name == active) ?? profiles.FirstOrDefault();
    }

    private bool Store(AppearanceProfile[] items, string? select, string message)
    {
        if (items.Length > 24) { PresetStatus.Text = "最多保留 24 套方案"; return false; }
        if (items.Any(x => string.IsNullOrWhiteSpace(x.Name))) { PresetStatus.Text = "请输入方案名称"; return false; }
        if (items.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Length)
        {
            PresetStatus.Text = "已存在同名方案，请换个名称。";
            return false;
        }
        Save(App.Options with { Profiles = items });
        if (Problem.IsOpen) return false;
        LoadProfiles(select);
        PresetStatus.Text = message;
        PresetName.Text = "";
        return true;
    }

    private void CaptureLayout_Click(object sender, RoutedEventArgs e)
    {
        var value = AppearanceProfile.Capture(PresetName.Text.Trim(), App.Options);
        Store([.. App.Options.Profiles, value], value.Name, "已保存当前布局");
    }

    private AppearanceProfile? _previous;
    private void ApplyProfile(AppearanceProfile profile)
    {
        var previous = App.Options;
        Save(profile.Apply(previous, useDevice: UseDevice.IsChecked == true, useBar: UseBar.IsChecked == true, useLaunch: UseLaunch.IsChecked == true, useWindow: UseWindow.IsChecked == true));
        if (Problem.IsOpen) return;
        _previous = AppearanceProfile.Capture("上次布局", previous);
        Build();
        PresetStatus.Text = $"已应用 {profile.Name}，启动设置将在下次打开应用时生效。";
    }

    private void ApplyLayout_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile != null) ApplyProfile(SelectedProfile);
        else PresetStatus.Text = "请先选择布局";
    }

    private void UndoLayout_Click(object sender, RoutedEventArgs e)
    {
        if (_previous != null) ApplyProfile(_previous);
        else PresetStatus.Text = "本页还没有切换布局";
    }

    private void RenameLayout_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is not { } selected) { PresetStatus.Text = "请先选择布局"; return; }
        var name = PresetName.Text.Trim();
        Store(App.Options.Profiles.Select(x => x == selected ? x with { Name = name } : x).ToArray(), name, "已更名");
    }

    private void CloneLayout_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is not { } selected) { PresetStatus.Text = "请先选择布局"; return; }
        var clone = selected with { Name = PresetName.Text.Trim() };
        Store([.. App.Options.Profiles, clone], clone.Name, "已复制方案");
    }

    private void ReplaceLayout_Click(object sender, RoutedEventArgs e)
    {
        ReplaceLayout.Hide();
        if (SelectedProfile is not { } selected) { PresetStatus.Text = "请先选择布局"; return; }
        var replacement = AppearanceProfile.Capture(selected.Name, App.Options);
        Store(App.Options.Profiles.Select(x => x == selected ? replacement : x).ToArray(), selected.Name, "已更新方案");
    }
    private AppearanceProfile? _removed;

    private void DeleteLayout_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is not { } selected) { PresetStatus.Text = "请先选择布局"; return; }
        if (Store(App.Options.Profiles.Where(p => p != selected).ToArray(), null, "已移除 " + selected.Name)) _removed = selected;
    }

    private void RecoverLayout_Click(object sender, RoutedEventArgs e)
    {
        if (_removed == null) { PresetStatus.Text = "没有可恢复的方案"; return; }
        if (Store([.. App.Options.Profiles, _removed], _removed.Name, "已恢复方案")) _removed = null;
    }
}
