using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class VolumePanel
{
    private bool _perApplication;
    private MixerChoice[] _choices = [];
    private bool _binding;

    private void ClearMixer()
    {
        _choices = [];
        _binding = true;
        Applications.ItemsSource = null;
        _binding = false;
        MixerInfo.Text = "";
    }

    private async Task ReadMixerAsync(CancellationToken token)
    {
        if (!Studio.Catalog.Enabled("mixer")) return;
        var (items, error) = await _volume.ListAsync(_role, token);
        if (token.IsCancellationRequested) return;
        var previous = _device?.Stamp;
        var selected = SessionMixer.Restore(items, previous);
        _choices = items;
        _binding = true;
        Applications.ItemsSource = items;
        Applications.SelectedItem = selected;
        _binding = false;
        Choose(selected);
        if (selected == null) Status.Text = error ?? (items.Length == 0 ?
            "此输出没有可调的应用。请先让目标应用播放声音，再刷新。" : previous != null ? "原会话已结束或更换输出，请重新选择。" : "请选择要调整的应用。");
        MixerInfo.Text = $"共 {items.Length} 个音频会话";
    }

    private void Application_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_binding && !_busy && _perApplication)
            Choose(Applications.SelectedItem as MixerChoice);
    }

    private void Choose(MixerChoice? item)
    {
        _device = item?.Device;
        _undo = null;
        UndoLevel.Visibility = Visibility.Collapsed;
        Controls.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        Capabilities.Visibility = Visibility.Collapsed;
        if (item == null)
        {
            Level.Text = Status.Text = Destination.Text = "";
            return;
        }
        Render(item.Device);
        Status.Text = item.Device.Stamp.Muted ? "此应用已静音" : "只调整当前应用会话";
    }

    private void UpdateMixerItem(OutputDevice device)
    {
        var current = SessionMixer.Restore(_choices, device.Stamp);
        if (current == null) return;
        int index = Array.IndexOf(_choices, current);
        _choices[index] = current with { Device = device };
        _binding = true;
        Applications.ItemsSource = _choices.ToArray();
        Applications.SelectedItem = _choices[index];
        _binding = false;
    }
}
