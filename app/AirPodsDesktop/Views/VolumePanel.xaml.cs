using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class VolumePanel : UserControl
{
    private readonly OutputVolume _volume;
    private OutputDevice? _device;
    private CancellationTokenSource? _lifetime;
    private int _role;
    private VolumeUndo? _undo;
    private int? _restorePreview;
    private bool _busy;

    public VolumePanel() : this(App.Volume) { }

    internal VolumePanel(bool mixer) : this(App.Volume)
    {
        if (mixer && Studio.Catalog.Enabled("mixer"))
        {
            Role.SelectedIndex = 2;
            SelectScope(2);
        }
    }

    internal VolumePanel(OutputVolume volume)
    {
        _volume = volume;
        InitializeComponent();
        if (!Studio.Catalog.Enabled("mixer"))
        {
            Role.Items.RemoveAt(3);
            Role.Items.RemoveAt(2);
        }
        Loaded += async (_, _) =>
        {
            _busy = false;
            _lifetime = new CancellationTokenSource();
            FitVolumePanel();
            if (_root != null) _root.Changed += Root_Changed;
            MotionFx.Arrive(Body, y: 5);
            await UpdateAsync();
        };
        Unloaded += (_, _) =>
        {
            if (_root != null) _root.Changed -= Root_Changed;
            _root = null;
            _lifetime?.Cancel();
            _lifetime?.Dispose();
            _lifetime = null;
            _restorePreview = null;
            _busy = false;
            _confirmedUnmute = false;
            ConfirmLouder.IsChecked = false;
            RiskDetails.Text = "";
            ConfirmLouder.Visibility = UndoLevel.Visibility = Controls.Visibility = Visibility.Collapsed;
            Capabilities.Text = "";
            Capabilities.Visibility = Visibility.Collapsed;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Preview, "待应用的音量百分比");
            Destination.Text = MixerInfo.Text = Level.Text = Status.Text = "";
            ClearMixer();
            _undo = null;
            _device = null;
        };
    }

    private XamlRoot? _root;
    private void Root_Changed(XamlRoot sender, XamlRootChangedEventArgs args) => FitVolumePanel();

    private void FitVolumePanel()
    {
        _root = XamlRoot;
        if (_root == null) return;
        Viewport.MaxHeight = Math.Clamp(_root.Size.Height - 58, 94, 420);
        Body.Width = Math.Clamp(_root.Size.Width - 72, 164, 280);
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await UpdateAsync();

    private async Task UpdateAsync(OutputRequest? edit = null)
    {
        if (!IsLoaded) return;
        if (edit != null && edit.Application != _perApplication) return;
        if (_perApplication && !Studio.Catalog.Enabled("mixer")) return;
        if (edit?.Application == true) edit = edit with { Master = _master?.Stamp };
        if (edit != null && (edit.Role != _role || edit.Expected == null || _device?.Stamp != edit.Expected)) return;
        if (_busy || _lifetime == null || !Studio.Catalog.Enabled("volume")) return;
        var token = _lifetime.Token;
        _busy = true;
        SetBusy(true);
        try
        {
            if (_perApplication && edit == null)
            {
                await ReadMixerAsync(token);
                return;
            }
            var result = await _volume.ExecuteAsync(edit ?? new(_role), token);
            if (token.IsCancellationRequested) return;
            _device = result.Error == null && VolumeSafety.SameTarget(edit?.Expected, result.Device?.Stamp)
                ? result.Device : null;
            Controls.Visibility = _device == null ? Visibility.Collapsed : Visibility.Visible;
            if (_device == null)
            {
                if (_perApplication) ClearMixer();
                _undo = null;
                _confirmedUnmute = false;
                UndoLevel.Visibility = ConfirmLouder.Visibility = Visibility.Collapsed;
                ConfirmLouder.IsChecked = false;
                ToolTipService.SetToolTip(Destination, null);
                Capabilities.Visibility = Visibility.Collapsed;
                Destination.Text = Level.Text = "";
                Status.Text = result.Error ?? "设备不可用，请刷新。";
                return;
            }
            if (edit is { Level: not null, Expected: { } original } && _device.Stamp.Level != original.Level)
                _undo = new(_role, _device.Stamp, original.Level);
            if (_undo?.ValidFor(_role, _device.Stamp) != true) _undo = null;
            UndoLevel.Visibility = _undo == null ? Visibility.Collapsed : Visibility.Visible;
            if (_undo != null) UndoLevel.Content = $"预览调整前的音量（{_undo.Previous}%）";
            Render(_device);
            if (_perApplication) UpdateMixerItem(_device);
            if (edit != null) MotionFx.Pop(Level, 1.04f);
            if (edit?.Mute is { } wanted && _device.Stamp.Muted != wanted)
                Status.Text = "设备未接受静音变更，请刷新后核对。";
            if (edit?.Level is { } level)
                Status.Text = level == _device.Stamp.Level ? "Windows 已确认音量。" :
                    _device.Stamp.Level == edit.Expected?.Level ? "设备回报的音量未改变，请检查设备支持的档位。" :
                    $"已按设备支持的档位调整为 {_device.Stamp.Level}%。";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _busy = false;
                SetBusy(false);
                if (_restorePreview is { } preview && _device != null) Preview.Value = preview;
                _restorePreview = null;
            }
        }
    }

    private void SetBusy(bool busy)
    {
        Refresh.IsEnabled = !busy;
        ReturnMaster.IsEnabled = !busy;
        if (busy) Status.Text = "正在核对音频输出…";
        Role.IsEnabled = AppFilter.IsEnabled = ActiveOnly.IsEnabled = Applications.IsEnabled = !busy;
        Mute.IsEnabled = !busy;
        Preview.IsEnabled = !busy;
        Steps.IsHitTestVisible = !busy;
        ResetPreview.IsEnabled = !busy && _device != null && (int)Preview.Value != _device.Stamp.Level;
        StepDown.IsEnabled = !busy && Preview.Value > 0;
        StepUp.IsEnabled = !busy && Preview.Value < 100;
        ConfirmLouder.IsEnabled = UndoLevel.IsEnabled = !busy;
        Apply.IsEnabled = !busy && _device != null && (int)Preview.Value != _device.Stamp.Level &&
            (!VolumeSafety.NeedsMaster(_device.Stamp, (int)Preview.Value, false) ||
                VolumeSafety.MatchesMaster(_master?.Stamp, _device.Stamp));
        Reading.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Render(OutputDevice device)
    {
        Destination.Text = string.IsNullOrWhiteSpace(device.Name) ? "Windows 默认输出" : device.Name;
        Capabilities.Text = device.Capabilities;
        Capabilities.Visibility = Capabilities.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(Destination, Destination.Text);
        _confirmedUnmute = false;
        ConfirmLouder.IsChecked = false;
        ConfirmLouder.Visibility = Visibility.Collapsed;
        _binding = true;
        Preview.Value = device.Stamp.Level;
        _binding = false;
        Apply.IsEnabled = false;
        Mute.IsEnabled = !_busy;
        StepDown.IsEnabled = !_busy && Preview.Value > 0;
        StepUp.IsEnabled = !_busy && Preview.Value < 100;
        ResetPreview.IsEnabled = false;
        Level.Text = $"{device.Stamp.Level}%";
        var scope = _perApplication ? "应用" : "系统";
        Mute.Content = device.Stamp.Muted ? $"取消{scope}静音" : $"{scope}静音";
        Apply.Content = _perApplication ? "调整此应用" : "调整系统音量";
        Status.Text = device.Stamp.Muted ? "已静音" : _perApplication ? "所选应用音量" :
            _role == 1 ? "Windows 默认通话输出音量" : "Windows 默认媒体输出音量";
    }

    private async void Role_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || Role.SelectedIndex < 0 || _busy) return;
        _undo = null;
        SelectScope(Role.SelectedIndex);
        await UpdateAsync();
    }

    private void SelectScope(int index)
    {
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Preview, "待应用的系统音量百分比");
        _role = index % 2;
        _perApplication = index >= 2;
        Refresh.Content = _perApplication ? "刷新应用列表" : "刷新输出";
        VolumeTitle.Text = _perApplication ? "应用混音器" : "系统音量";
        MixerPicker.Visibility = _perApplication ? Visibility.Visible : Visibility.Collapsed;
        MixerSettings.Visibility = MixerPicker.Visibility;
        ReturnMaster.Visibility = MixerPicker.Visibility;
        ClearMixer();
        _device = null;
        Controls.Visibility = Visibility.Collapsed;
        Capabilities.Visibility = Visibility.Collapsed;
        Destination.Text = Status.Text = Level.Text = "";
    }

    private async void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (!Mute.IsEnabled || _device is not { Stamp: var stamp }) return;
        if (stamp.Muted && !Approve(stamp, stamp.Level, true)) return;
        await UpdateAsync(new(_role, stamp, Mute: !stamp.Muted));
    }

    private void Preview_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_binding || _busy || _device is not { Stamp: var stamp }) return;
        var next = (int)e.NewValue;
        StepDown.IsEnabled = next > 0;
        StepUp.IsEnabled = next < 100;
        ResetPreview.IsEnabled = next != stamp.Level;
        _confirmedUnmute = false;
        ConfirmLouder.IsChecked = false;
        ConfirmLouder.Visibility = VolumeSafety.NeedsConfirmation(stamp, next) ? Visibility.Visible : Visibility.Collapsed;
        if (ConfirmLouder.Visibility == Visibility.Visible) DescribeRisk(next, false);
        if (VolumeSafety.NeedsMaster(stamp, next, false) && !VolumeSafety.MatchesMaster(_master?.Stamp, stamp))
        {
            Apply.IsEnabled = false;
            ConfirmLouder.Visibility = Visibility.Collapsed;
            Mute.IsEnabled = !stamp.Muted;
            Level.Text = $"{stamp.Level}% → {next}%";
            Status.Text = "系统音量暂时不可用，可先调低应用音量或刷新。";
            return;
        }
        Apply.IsEnabled = next != stamp.Level;
        Mute.IsEnabled = !stamp.Muted || next == stamp.Level;
        Level.Text = next != stamp.Level ? $"{stamp.Level}% → {next}%" : $"{next}%";
        Status.Text = next == stamp.Level ? stamp.Muted ? "已静音" : "音量未变" :
            stamp.Muted ? "已静音。请先应用或还原预览，再取消静音。" :
            _perApplication ? "预览中，应用后只调整所选会话。" : "预览中，应用后才会调整 Windows 音量。";
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_device is not { Stamp: var stamp } || !Apply.IsEnabled) return;
        if (!Approve(stamp, (int)Preview.Value)) return;
        await UpdateAsync(new(_role, stamp, Level: (int)Preview.Value));
    }

    private void Step_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy && sender is Button { Tag: string value } && int.TryParse(value, out int step))
            Preview.Value = Math.Clamp(Preview.Value + step, 0, 100);
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy && _device != null) Preview.Value = _device.Stamp.Level;
    }

    private bool Approve(OutputStamp current, int target, bool unmute = false)
    {
        if (VolumeSafety.NeedsMaster(current, target, unmute) && !VolumeSafety.MatchesMaster(_master?.Stamp, current))
        {
            Status.Text = "无法核对系统总音量，请先刷新应用列表。";
            Refresh.Focus(FocusState.Keyboard);
            return false;
        }
        if (!VolumeSafety.NeedsConfirmation(current, target, unmute)) return true;
        if (_busy || _device?.Stamp != current) return false;
        if (ConfirmLouder.IsChecked == true && _confirmedUnmute == unmute) return true;
        _confirmedUnmute = unmute;
        ConfirmLouder.IsChecked = false;
        ConfirmLouder.Visibility = Visibility.Visible;
        Status.Text = unmute ? $"即将以 {target}% 取消静音，请核对音量。" : $"即将调高至 {target}%，请核对音量。";
        DescribeRisk(target, unmute);
        ConfirmLouder.Focus(FocusState.Keyboard);
        ConfirmLouder.StartBringIntoView();
        return false;
    }

    private void DescribeRisk(int target, bool unmute)
    {
        string action = unmute ? $"以 {target}% 取消静音" : $"将音量调到 {target}%";
        string scope = _perApplication ? (Applications.SelectedItem as MixerChoice)?.Name ?? "应用" :
            _role == 1 ? "通话输出" : "媒体输出";
        string master = _perApplication && _master is { Stamp: var stamp } ? $"，系统总音量 {stamp.Level}%" : "";
        RiskDetails.Text = $"已核对{scope}，确认{action}{master}";
    }

    private bool _confirmedUnmute;

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy && _device != null && _undo?.ValidFor(_role, _device.Stamp) == true)
            Preview.Value = _undo.Previous;
    }

    private async void SoundSettings_Click(object sender, RoutedEventArgs e) =>
        await OpenSettingsAsync("ms-settings:sound");

    private async void MixerSettings_Click(object sender, RoutedEventArgs e) =>
        await OpenSettingsAsync("ms-settings:apps-volume");

    private async Task OpenSettingsAsync(string address)
    {
        try
        {
            if (await Windows.System.Launcher.LaunchUriAsync(new Uri(address))) return;
        }
        catch (System.Runtime.InteropServices.COMException) { }
        if (IsLoaded) Status.Text = "请手动打开 Windows 设置中的「系统」和「声音」。";
    }
}
