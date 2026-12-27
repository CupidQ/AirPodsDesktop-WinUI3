using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class VolumePanel
{
    private bool _perApplication;
    private OutputDevice? _master;
    private MixerChoice[] _choices = [];
    private bool _binding;

    private void ClearMixer()
    {
        ToolTipService.SetToolTip(Destination, null);
        _choices = [];
        _master = null;
        EditingTarget.Visibility = Visibility.Collapsed;
        EditingTarget.Text = "";
        RiskDetails.Text = "";
        ToolTipService.SetToolTip(EditingTarget, null);
        ActiveOnly.Visibility = Visibility.Collapsed;
        ActiveOnly.IsChecked = false;
        _binding = true;
        AppFilter.Text = "";
        AppFilter.Visibility = Visibility.Collapsed;
        Applications.ItemsSource = null;
        _binding = false;
        MixerInfo.Text = "";
    }

    private async Task ReadMixerAsync(CancellationToken token)
    {
        if (!Studio.Catalog.Enabled("mixer")) return;
        var (items, error) = await _volume.ListAsync(_role, token);
        if (token.IsCancellationRequested) return;
        var output = error == null && items.Length != 0 ?
            await _volume.ExecuteAsync(new(_role), token) : null;
        if (token.IsCancellationRequested) return;
        _master = output?.Error == null && VolumeSafety.SameTarget(null, output?.Device?.Stamp)
            ? output?.Device : null;
        if (items.Length > 0 && items.Any(x => x.Device.Stamp.Id != (_master?.Stamp.Id ?? items[0].Device.Stamp.Id)))
        {
            ClearMixer();
            Choose(null);
            Status.Text = "系统切换了音频输出，请刷新应用列表。";
            return;
        }
        var previous = _device?.Stamp;
        _choices = items;
        ActiveOnly.Visibility = items.Any(i => !i.Active) ? Visibility.Visible : Visibility.Collapsed;
        if (ActiveOnly.Visibility == Visibility.Collapsed) ActiveOnly.IsChecked = false;
        AppFilter.Visibility = items.Length > 5 || AppFilter.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        BindMixer(previous, error);
    }

    private void BindMixer(OutputStamp? previous, string? error = null)
    {
        var visible = FilteredSessions();
        var selected = SessionMixer.Restore(visible, previous);
        _binding = true;
        Applications.ItemsSource = visible;
        Applications.SelectedItem = selected;
        _binding = false;
        var keep = previous != null && previous == selected?.Device.Stamp && selected?.Device.Stamp == _device?.Stamp;
        int oldPreview = (int)Preview.Value;
        Choose(selected);
        if (keep && oldPreview != _device!.Stamp.Level)
        {
            if (_busy) _restorePreview = oldPreview;
            else Preview.Value = oldPreview;
        }
        Applications.PlaceholderText = visible.Length == 0 ? "没有匹配的会话" : "选择应用";
        if (selected == null)
            Status.Text = error ?? (_choices.Length == 0 ? "此输出没有可调的应用，请播放声音后刷新。" :
                visible.Length == 0 ? "没有符合条件的应用，请调整筛选。" :
                previous != null ? "原会话已结束、被隐藏或更换输出，请重新选择。" : "请选择要调整的应用。");
        if (selected == null) MixerInfo.Text = $"共 {_choices.Length} 个音频会话 · {_choices.Count(i => i.Active)} 个活跃";
    }

    private MixerChoice[] FilteredSessions() =>
        _choices.Where(i => (ActiveOnly.IsChecked != true || i.Active) &&
            i.Name.Contains(AppFilter.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();

    private void FilterSessions_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy) BindMixer(_device?.Stamp);
    }

    private void Application_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_binding && !_busy && _perApplication)
            Choose(Applications.SelectedItem as MixerChoice);
    }

    private void Choose(MixerChoice? item)
    {
        if (item == null)
        {
            ToolTipService.SetToolTip(Destination, null);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Preview, "待应用的音量百分比");
        }
        _device = item?.Device;
        EditingTarget.Text = item == null ? "" : item.Name + "  ·  应用音量";
        EditingTarget.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(EditingTarget, item?.Name);
        if (item == null || _undo?.ValidFor(_role, item.Device.Stamp) != true) _undo = null;
        UndoLevel.Visibility = _undo == null ? Visibility.Collapsed : Visibility.Visible;
        ConfirmLouder.IsChecked = false;
        ConfirmLouder.Visibility = Visibility.Collapsed;
        RiskDetails.Text = "";
        _confirmedUnmute = false;
        Controls.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        Capabilities.Visibility = Visibility.Collapsed;
        if (item == null)
        {
            Level.Text = Status.Text = Destination.Text = "";
            return;
        }
        Render(item.Device);
        MixerInfo.Text = SessionMixer.MasterNotice(_master?.Stamp, item.Device.Stamp);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Preview, $"{item.Name} 的音量百分比");
        Status.Text = item.Device.Stamp.Muted ? "此应用已静音" :
            !item.Active ? "应用当前没有活跃音频，重新播放时可能创建新会话。" :
            item.Device.Stamp.Level == 0 ? "此应用音量为零，请调高预览并应用。" : "只调整当前应用会话";
    }

    private void UpdateMixerItem(OutputDevice device)
    {
        var current = SessionMixer.Restore(_choices, device.Stamp);
        if (current == null) return;
        int index = Array.IndexOf(_choices, current);
        _choices[index] = current with { Device = device };
        _binding = true;
        Applications.ItemsSource = FilteredSessions();
        Applications.SelectedItem = _choices[index];
        _binding = false;
    }

    private void AppFilter_Changed(object sender, TextChangedEventArgs e)
    {
        if (_perApplication && !_busy && !_binding && _choices.Length != 0)
            BindMixer(_device?.Stamp);
    }

    private void ReturnMaster_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !_perApplication) return;
        Role.SelectedIndex = _role;
    }
}
