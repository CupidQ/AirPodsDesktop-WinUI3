using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{

    private AppearanceProfile? SelectedProfile => PresetBox.SelectedItem as AppearanceProfile;

    private void LoadProfiles(string? active = null)
    {
        IncludeName.IsChecked = false;
        Presets.Visibility = Studio.Catalog.Enabled("profiles") ? Visibility.Visible : Visibility.Collapsed;
        PresetBox.Header = $"已保存的布局  ·  {App.Options.Profiles.Length} / 24";
        var profiles = App.Options.Profiles.Where(p => p.Name.Contains(FilterProfiles.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        PresetBox.ItemsSource = profiles;
        PresetBox.SelectedItem = profiles.FirstOrDefault(p => p.Name == active) ?? profiles.FirstOrDefault();
        PresetBox.PlaceholderText = App.Options.Profiles.Length == 0 ? "暂无方案" : "未找到匹配的方案";
        PreviewLayout();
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
        FilterProfiles.Text = "";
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

    private void ApplyProfile(AppearanceProfile profile)
    {
        var next = Scoped(profile);
        if (next == App.Options) { PresetStatus.Text = "所选范围与当前布局一致。"; return; }
        Save(next);
        if (Problem.IsOpen) return;
        Build();
        PresetStatus.Text = $"已应用 {profile.Name}，启动设置将在下次打开应用时生效。";
    }

    private void ApplyLayout_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile != null) ApplyProfile(SelectedProfile);
        else PresetStatus.Text = "请先选择布局";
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
    private int _removedIndex;

    private void DeleteLayout_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is not { } selected) { PresetStatus.Text = "请先选择布局"; return; }
        int index = Array.IndexOf(App.Options.Profiles, selected);
        if (Store(App.Options.Profiles.Where(p => p != selected).ToArray(), null, "已移除 " + selected.Name))
        {
            _removed = selected;
            _removedIndex = index;
        }
    }

    private void RecoverLayout_Click(object sender, RoutedEventArgs e)
    {
        if (_removed == null) { PresetStatus.Text = "没有可恢复的方案"; return; }
        var items = App.Options.Profiles.ToList();
        items.Insert(Math.Clamp(_removedIndex, 0, items.Count), _removed);
        if (Store(items.ToArray(), _removed.Name, "已恢复原顺序")) _removed = null;
    }

    private void Layout_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IncludeName != null) IncludeName.IsChecked = false;
        PreviewLayout();
    }

    private void PreviewLayout()
    {
        if (Differences == null || ApplySelected == null) return;
        bool picked = SelectedProfile != null;
        PreviewChanges.Visibility = picked ? Visibility.Visible : Visibility.Collapsed;
        ApplySelected.IsEnabled = false;
        if (SelectedProfile is not { } selected) { Differences.Text = ""; return; }
        var scoped = Scoped(selected);
        var delta = DescribeChanges(scoped);
        Differences.Text = delta.Length == 0 ? "与当前布局一致" : string.Join("\n", delta);
        PreviewChanges.Header = $"预览更改  ·  {delta.Length} 项";
        ApplySelected.IsEnabled = delta.Length > 0;
    }
    private void Scope_Click(object sender, RoutedEventArgs e) => PreviewLayout();

    private void PromoteLayout_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is not { } selected) { PresetStatus.Text = "请先选择布局"; return; }
        if (selected == App.Options.Profiles.FirstOrDefault())
        {
            PresetStatus.Text = "这个方案已在首位。";
            return;
        }
        Store([selected, .. App.Options.Profiles.Where(p => p != selected)], selected.Name, "已置顶，打开本页时优先选中");
    }
    private void FilterProfiles_Changed(object sender, TextChangedEventArgs e) { if (IsLoaded) LoadProfiles(SelectedProfile?.Name); }

    private void CompactLayout_Click(object sender, RoutedEventArgs e) =>
        ApplyProfile(AppearanceProfile.Capture("小屏工作", new DesktopPreferences { Navigation = 1, BarDensity = 1, PaneSize = 1, DeviceDensity = 1, WindowSize = 1 }));

    private void LivingRoomLayout_Click(object sender, RoutedEventArgs e) =>
        ApplyProfile(AppearanceProfile.Capture("客厅远看", new DesktopPreferences { LargeNumbers = true, BarDensity = 2, PaneSize = 2, WindowSize = 2, DeviceDensity = 2 }));

    private void ReadingLayout_Click(object sender, RoutedEventArgs e) =>
        ApplyProfile(AppearanceProfile.Capture("安静阅读", new DesktopPreferences { Motion = 2, Material = 3, NoArt = true, NoSignal = true, HideScan = true, HideTracks = true, NoImbalance = true }));

    private void TouchLayout_Click(object sender, RoutedEventArgs e) =>
        ApplyProfile(AppearanceProfile.Capture("单手触控", new DesktopPreferences { Navigation = 3, BarDensity = 2, VerticalTiles = true, MiniSize = 2, LargeNumbers = true }));

    private DesktopPreferences Scoped(AppearanceProfile profile) =>
        profile.Apply(App.Options, useDevice: UseDevice.IsChecked == true, useBar: UseBar.IsChecked == true,
            useLaunch: UseLaunch.IsChecked == true, useWindow: UseWindow.IsChecked == true,
            useMotion: UseMotion.IsChecked == true, useMini: UseMini.IsChecked == true);

    private void SetScope(bool all)
    {
        UseWindow.IsChecked = UseLaunch.IsChecked = UseDevice.IsChecked = UseBar.IsChecked = UseMini.IsChecked = all;
        UseMotion.IsChecked = true;
        PreviewLayout();
    }

    private void OnlyMotion_Click(object sender, RoutedEventArgs e) => SetScope(false);
    private void AllScope_Click(object sender, RoutedEventArgs e) => SetScope(true);

    private static string[] DescribeChanges(DesktopPreferences scoped) =>
        StyleOption.All.Where(o => o.Read(scoped) != o.Read(App.Options))
            .Select(o => $"{o.Title}   ·   {o.Label(App.Options)} → {o.Label(scoped)}").ToArray();
}
