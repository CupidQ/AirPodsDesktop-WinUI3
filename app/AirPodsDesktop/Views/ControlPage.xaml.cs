using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace AirPodsDesktop.Views;

public sealed partial class ControlPage : Page
{
    private readonly DispatcherTimer _pollTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _loaded, _busy, _polling, _rendering;
    private int _version;
    private CancellationTokenSource? _lifetime;
    private ControlEndpoint? _lastDevice;
    private ControlEndpoint[] _endpoints = [];
    private int? _previousMode;
    private ControlSnapshot? _snapshot;

    public ControlPage()
    {
        InitializeComponent();
        _pollTimer.Tick += async (_, _) => await PollAsync();
        Loaded += async (_, _) =>
        {
            _loaded = true;
            _lifetime = new();
            _busy = false;
            ++_version;
            await RefreshDevicesAsync();
            if (_loaded) _pollTimer.Start();
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            ++_version;
            _pollTimer.Stop();
            _lifetime?.Cancel();
            _lifetime?.Dispose();
            _lifetime = null;
        };
    }

    private void ManageConnection_Click(object sender, RoutedEventArgs e)
    {
        ShowConnection(ManageConnection.IsChecked == true);
        if (ConnectionCard.Visibility == Visibility.Visible)
            MotionFx.Arrive(ConnectionCard, y: -7);
    }

    private void ShowConnection(bool expanded)
    {
        bool active = _snapshot?.Phase == "connected";
        ManageConnection.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        ManageConnection.IsChecked = active && expanded;
        SetupIntro.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        ListeningCard.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        ConnectionCard.Visibility = !active || expanded ? Visibility.Visible : Visibility.Collapsed;
    }

    private void DeviceSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loaded) UpdateEnabled();
    }

    private void UpdateEnabled()
    {
        var connected = _snapshot?.Phase == "connected";
        DeviceSelector.IsEnabled = !_busy;
        ManageConnection.IsEnabled = !_busy;
        RefreshButton.IsEnabled = !_busy;
        var selected = DeviceSelector.SelectedItem as ControlEndpoint;
        var current = connected && selected != null && selected.Path == _snapshot?.Device?.Path;
        ConnectButton.IsEnabled = !_busy && selected != null && !current;
        ConnectButton.Content = current ? "已连接" : connected ? "切换耳机" : "连接控制通道";
        TargetHint.Text = selected == null
            ? (_endpoints.Length > 0 ? "从列表中选择一副耳机，不会自动连接。" : "")
            : connected && !current ? $"切换至 {selected.Name} 会断开 {_snapshot?.Device?.Name} 的控制通道。" : "";
        TargetHint.Visibility = TargetHint.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        DisconnectButton.IsEnabled = !_busy && (_snapshot?.Phase is "connected" or "error" or "connecting");
        ConnectButton.Visibility = _endpoints.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        DisconnectButton.Visibility = _snapshot?.Phase is "connected" or "error" or "connecting"
            ? Visibility.Visible : Visibility.Collapsed;
        ArrangeActions(ControlActions.ActualWidth);
        OffOption.IsEnabled = AncOption.IsEnabled = AwareOption.IsEnabled = !_busy && connected && _snapshot?.ListeningMode != null;
        AdaptiveOption.IsEnabled = AncOption.IsEnabled && _snapshot?.AdaptiveSupported == true;
        ConversationCheck.IsEnabled = !_busy && connected && _snapshot?.ConversationAwareness != null;
        OneEarCheck.IsEnabled = !_busy && connected && _snapshot?.OneEarAnc != null;
        DuckCheck.IsEnabled = !_busy && connected && (_snapshot?.ConversationAwareness == true || _snapshot?.DuckEnabled == true);
        StopDuck.IsEnabled = !_busy && _snapshot?.DuckEnabled == true;
        RestoreMode.IsEnabled = !_busy && connected && _previousMode is >= 1 and <= 4 &&
            (_previousMode != 4 || _snapshot?.AdaptiveSupported == true);
        bool scenes = AncOption.IsEnabled && ConversationCheck.IsEnabled;
        int? active = ControlChoice.ActiveScene(_snapshot);
        FocusScene.IsEnabled = scenes && active != 2;
        TalkScene.IsEnabled = scenes && active != 3;
        FocusLabel.Text = active == 2 ? "✓  专注  ·  使用中" : "专注";
        TalkLabel.Text = active == 3 ? "✓  交流  ·  使用中" : "交流";
        FocusLabel.Style = active == 2 ? (Style)Application.Current.Resources["CurrentSceneLabel"] : null;
        TalkLabel.Style = active == 3 ? (Style)Application.Current.Resources["CurrentSceneLabel"] : null;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(FocusScene, active == 2 ? "使用中" : "");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(TalkScene, active == 3 ? "使用中" : "");
        SceneHint.Text = "场景需要耳机同时回传听音模式和对话感知。";
        SceneHint.Visibility = !_busy && !scenes ? Visibility.Visible : Visibility.Collapsed;
        Reconnect.Visibility = _lastDevice != null && !connected ? Visibility.Visible : Visibility.Collapsed;
        var canReconnect = _endpoints.Any(item => item.Path == _lastDevice?.Path);
        Reconnect.IsEnabled = !_busy && canReconnect;
        if (_lastDevice != null)
            ReconnectText.Text = canReconnect ? $"重新连接 {_lastDevice.Name}" : $"上次使用的 {_lastDevice.Name} 暂不可用";
        BusyRing.IsActive = _busy && MotionFx.Enabled;
        BusyRing.Visibility = BusyRing.IsActive ? Visibility.Visible : Visibility.Collapsed;
        RefreshButton.Content = _busy ? "处理中…" : "刷新设备";
    }

    private void ControlActions_SizeChanged(object sender, SizeChangedEventArgs e) => ArrangeActions(e.NewSize.Width);

    private void ArrangeActions(double width)
    {
        Button[] actions = [RefreshButton, ConnectButton, DisconnectButton];
        var visible = actions.Where(b => b.Visibility == Visibility.Visible).ToArray();
        if (visible.Length == 0) return;
        int columns = width >= visible.Length * 164 ? visible.Length : 1;
        for (var i = 0; i < visible.Length; i++)
        {
            Grid.SetRow(visible[i], i / columns);
            Grid.SetColumn(visible[i], i % columns * (6 / columns));
            Grid.SetColumnSpan(visible[i], 6 / columns);
        }
    }

    private void Render(ControlSnapshot state)
    {
        if (!_loaded) return;
        if (!_busy && _snapshot != null && (_snapshot.ConnectionId != state.ConnectionId ||
            _snapshot.Revision != state.Revision))
            ActionText.Text = state.Phase == "connected" ? "已同步耳机的最新设置。" : "";
        bool sameSession = ControlIntent.SameConnection(_snapshot, state);
        if (!sameSession) _previousMode = null;
        else if (state.ListeningMode != null && _snapshot?.ListeningMode is int previous && previous != state.ListeningMode)
            _previousMode = previous;
        UpdateModeCard(_snapshot, state);
        if (state is { Phase: "connected", Device: not null } && !sameSession)
            DeviceSelector.SelectedItem = ControlChoice.Select(_endpoints, null, state.Device.Path);
        bool keepExpanded = ManageConnection.IsChecked == true && sameSession;
        if (!sameSession)
        {
            ModeHistory.IsExpanded = false;
            ConversationOptions.IsExpanded = false;
        }
        _snapshot = state;
        ShowConnection(keepExpanded);
        if (!sameSession && state.Phase == "connected")
        {
            ControlScroll.ChangeView(null, 0, null, true);
            MotionFx.Arrive(ModeCard, y: -6);
            MotionFx.Arrive(ModeSelector, delay: 48, y: 8);
            MotionFx.Arrive(Scenes, delay: 86, y: 6);
        }
        if (state.Phase == "connected" && state.Device != null) _lastDevice = state.Device;
        _rendering = true;
        try
        {
            ConnectionText.Visibility = _endpoints.Length == 0 && state.Phase == "disconnected"
                ? Visibility.Collapsed : Visibility.Visible;
            ConnectionText.Text = state.Device is null ? state.Message : $"{state.Device.Name}：{state.Message}";
            Capabilities.Text = $"听音模式    {Support(state.ListeningMode != null)}\n" +
                $"自适应模式    {Support(state.AdaptiveSupported && state.ListeningMode != null)}\n" +
                $"对话感知    {Support(state.ConversationAwareness != null)}\n" +
                $"单耳降噪    {Support(state.OneEarAnc != null)}";
            ModeText.Text = state.Device?.Name ?? "听音模式";
            ToolTipService.SetToolTip(ModeText, ModeText.Text);
            ShowMode(state.ListeningMode);
            var adaptiveHint = state.ListeningMode == null ? "等待耳机回传听音模式。" :
                state.AdaptiveSupported ? "根据周围环境自动调节" : "尚未确认这副耳机支持自适应模式。";
            ToolTipService.SetToolTip(AdaptiveOption, adaptiveHint);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(AdaptiveOption, adaptiveHint);
            if (state.Phase == "connected" && ActionText.Text.Length == 0)
                ActionText.Text = state.ListeningMode == null ? "正在等待耳机回传听音模式。" :
                    !state.AdaptiveSupported ? adaptiveHint : "选择模式后，将等待耳机确认。";
            RestoreMode.Content = _previousMode.HasValue ? "切回" + ModeName(_previousMode) : "暂无上一模式";
            RestoreMode.Visibility = _previousMode.HasValue ? Visibility.Visible : Visibility.Collapsed;
            ConversationCheck.IsChecked = state.ConversationAwareness;
            OneEarCheck.IsChecked = state.OneEarAnc;
            DuckCheck.IsChecked = state.DuckEnabled;
            DuckStatus.Visibility = state.DuckEnabled ? Visibility.Visible : Visibility.Collapsed;
            DuckMessage.Text = state.VolumeMessage ?? (state.ConversationAwareness != true
                ? "已暂停。重新开启耳机对话感知后，系统音量将继续联动。"
                : state.Speaking == true ? "正在对话，已请求降低输出音量。"
                : "等待对话。手动修改过的音量会保留。");
            SpeakingText.Text = state.ConversationAwareness switch
            {
                null => "尚未收到对话感知设置。",
                false => "对话感知已关闭。",
                _ => state.Speaking switch { true => "正在对话", false => "未在对话", _ => "等待耳机回传对话状态" }
            };
            SingleHint.Visibility = state.OneEarAnc.HasValue ? Visibility.Collapsed : Visibility.Visible;
            DuckHelp.Text = (state.ConversationAwareness == true ? "" : "请先开启对话感知。") +
                "联动会把系统默认输出的所有应用音量降至原来的 30%，对话结束后恢复。若中途手动调整，保留新值。";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(DuckCheck, DuckHelp.Text);
            VolumeText.Text = state.VolumeMessage ?? "";
            VolumeText.Visibility = state.VolumeMessage == null ? Visibility.Collapsed : Visibility.Visible;
        }
        finally { _rendering = false; UpdateEnabled(); }
    }

    private static ControlSnapshot Unavailable() =>
        new("error", null, null, null, null, null, false, false, null, "无法读取当前耳机状态，请刷新设备。");

    private async Task PollAsync()
    {
        if (!_loaded || _busy || _polling || _lifetime == null) return;
        _polling = true;
        var version = _version;
        try
        {
            var state = await App.Controls.StateAsync(_lifetime.Token);
            if (_loaded && version == _version && !_busy && state != _snapshot) Render(state);
        }
        catch (Exception ex)
        {
            if (_loaded && version == _version && !_busy)
            {
                if (_snapshot?.Phase != "error") Render(Unavailable());
                SetupFeedback.Text = ex.Message;
                SetupFeedback.Visibility = Visibility.Visible;
            }
        }
        finally { _polling = false; }
    }

    private async Task RefreshDevicesAsync()
    {
        var version = _version + 1;
        await PerformAsync(async token =>
        {
            var selected = (DeviceSelector.SelectedItem as ControlEndpoint)?.Path;
            var devices = await App.Controls.ListDevicesAsync(token);
            if (!_loaded || version != _version) return;
            PresentDevices(devices, selected);
        });
    }

    private void PresentDevices(ControlDevices devices, string? selected)
    {
        _endpoints = devices.Devices;
        DeviceSelector.ItemsSource = _endpoints;
        DeviceSelector.SelectedItem = ControlChoice.Select(_endpoints, selected,
            _snapshot?.Phase == "connected" ? _snapshot.Device?.Path : null);
        DriverPanel.IsExpanded = _endpoints.Length == 0;
        DriverText.Text = devices.Error ?? (_endpoints.Length == 0
            ? "确认耳机已在 Windows 蓝牙设置中配对并连接，再检查 MagicAAP 驱动。如已安装，请退出占用控制通道的其他应用并刷新。"
            : "控制接口已就绪。如果无法连接，请退出正在使用该通道的其他应用后重试。");
        DeviceSelector.Header = $"选择要控制的耳机（{_endpoints.Length}）";
        DeviceSelector.Visibility = _endpoints.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SetupTitle.Text = devices.Error != null ? "无法读取控制设备" :
            _endpoints.Length == 0 ? "未找到控制接口" : "选择耳机";
        SetupTitle.Visibility = _endpoints.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        UpdateEnabled();
    }

    private async Task PerformAsync(Func<CancellationToken, Task> operation, Func<ControlSnapshot, bool>? confirmed = null)
    {
        if (_busy || !_loaded || _lifetime == null) return;
        var cancellation = _lifetime.Token;
        _busy = true;
        var version = ++_version;
        UpdateEnabled();
        SetupFeedback.Visibility = Visibility.Collapsed;
        ActionText.Text = confirmed != null ? "正在等待耳机确认…" : "";
        try
        {
            await operation(cancellation);
            cancellation.ThrowIfCancellationRequested();
            var state = await App.Controls.StateAsync(cancellation);
            if (_loaded && version == _version)
            {
                Render(state);
                if (confirmed != null)
                    ActionText.Text = confirmed(state)
                        ? "耳机已确认设置" : "回读时耳机或设置已变化，请核对当前值。";
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_loaded && version == _version)
            {
                ActionText.Text = ex.Message;
                SetupFeedback.Text = ex.Message;
                SetupFeedback.Visibility = ConnectionCard.Visibility;
                MotionFx.Arrive(ConnectionCard.Visibility == Visibility.Visible ? SetupFeedback : ActionText, x: -7, y: 0);
                if (_snapshot is { } previous) Render(previous);
            }
            if (cancellation.IsCancellationRequested) return;
            try
            {
                var state = await App.Controls.StateAsync(cancellation);
                if (_loaded && version == _version) Render(state);
            }
            catch
            {
                if (_loaded && version == _version)
                {
                    // Keep the original operation error but never leave a stale session actionable.
                    Render(Unavailable());
                    SetupFeedback.Visibility = Visibility.Visible;
                }
            }
        }
        finally
        {
            if (_loaded && version == _version)
            {
                _busy = false;
                UpdateEnabled();
            }
        }
    }

    private static void Require(ControlResult result)
    {
        if (!result.Ok) throw new InvalidOperationException(result.Error ?? "耳机控制失败");
    }

    private Task SetAsync(uint setting, uint value)
    {
        if (_snapshot == null) return Task.CompletedTask;
        var intent = new ControlIntent(_snapshot, setting, value);
        return PerformAsync(async token =>
        {
            if (setting is 1 or 2)
                ActionText.Text = $"等待耳机确认{(value == 1 ? "开启" : "关闭")}{(setting == 1 ? "对话感知" : "单耳降噪")}…";
            if (setting == 0) ActionText.Text = $"正在等待耳机确认「{ModeName((int)value)}」…";
            Require(await App.Controls.SetAsync(intent, token));
        }, confirmed: intent.Confirmed);
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshDevicesAsync();
    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (!ConnectButton.IsEnabled || DeviceSelector.SelectedItem is not ControlEndpoint device) return;
        await PerformAsync(async token => Require(await App.Controls.ConnectAsync(device.Path, token)));
    }
    private async void Disconnect_Click(object sender, RoutedEventArgs e)
        => await PerformAsync(async token => Require(await App.Controls.DisconnectAsync(token)));

    private ToggleButton[] Modes => [OffOption, AncOption, AwareOption, AdaptiveOption];

    private void ShowMode(int? mode)
    {
        var buttons = Modes;
        for (int i = 0; i < buttons.Length; i++) buttons[i].IsChecked = mode == i + 1;
    }

    private void Modes_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var columns = e.NewSize.Width < 380 ? 2 : 4;
        var buttons = Modes;
        for (int i = 0; i < buttons.Length; i++)
        {
            Grid.SetRow(buttons[i], i / columns);
            Grid.SetColumn(buttons[i], i % columns * (4 / columns));
            Grid.SetColumnSpan(buttons[i], 4 / columns);
        }
    }

    private async void Mode_Click(object sender, RoutedEventArgs e)
    {
        ShowMode(_snapshot?.ListeningMode);
        if (_rendering || !_loaded || _busy || sender is not ToggleButton button) return;
        if (uint.TryParse(button.Tag?.ToString(), out var mode) && mode != _snapshot?.ListeningMode)
            await SetAsync(0, mode);
    }

    private async void Conversation_Click(object sender, RoutedEventArgs e)
        => await SetSwitchAsync(ConversationCheck, _snapshot?.ConversationAwareness, 1);

    private async void OneEar_Click(object sender, RoutedEventArgs e)
        => await SetSwitchAsync(OneEarCheck, _snapshot?.OneEarAnc, 2);

    private Task SetSwitchAsync(CheckBox check, bool? confirmed, uint setting)
    {
        var requested = check.IsChecked;
        check.IsChecked = confirmed;
        if (_busy || _rendering || confirmed == null || requested == null || requested == confirmed)
            return Task.CompletedTask;
        return SetAsync(setting, requested.Value ? 1u : 0u);
    }

    private async void Duck_Click(object sender, RoutedEventArgs e)
    {
        var enable = DuckCheck.IsChecked == true;
        DuckCheck.IsChecked = _snapshot?.DuckEnabled == true;
        if (_snapshot == null || _busy || _rendering || enable == _snapshot.DuckEnabled) return;
        var revision = _snapshot.Revision;
        await PerformAsync(async token =>
            Require(await App.Controls.SetDuckAsync(enable, revision, token)));
    }

    private async void DriverHelp_Click(object sender, RoutedEventArgs e)
    {
        const string address = "https://help.magicpods.app/fun-magicaap/";
        try { if (await Windows.System.Launcher.LaunchUriAsync(new Uri(address))) return; }
        catch { /* Fall back to selectable text. */ }
        DriverText.Text = "请在浏览器中打开 " + address;
        DriverText.IsTextSelectionEnabled = true;
    }

    private async void RestoreMode_Click(object sender, RoutedEventArgs e)
    {
        if (_previousMode is int mode) await SetAsync(0, (uint)mode);
    }

    private static string Support(bool known) => known ? "可用" : "未确认";

    private async void Scene_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !uint.TryParse(button.Tag?.ToString(), out var mode) ||
            _snapshot is not { ConversationAwareness: not null } before || mode is not (2 or 3)) return;
        var first = new ControlIntent(before, 0, mode);
        await PerformAsync(async token =>
        {
            ActionText.Text = $"正在应用{(mode == 2 ? "专注" : "交流")}场景的{ModeName((int)mode)}…";
            Require(await App.Controls.SetAsync(first, token));
            var current = await App.Controls.StateAsync(token);
            token.ThrowIfCancellationRequested();
            if (!first.CanContinueScene(current))
                throw new InvalidOperationException("耳机、模式或对话感知已变化，已停止应用场景。");
            ActionText.Text = "模式已确认，正在应用对话感知…";
            var next = new ControlIntent(current, 1, mode == 3 ? 1u : 0u);
            var result = await App.Controls.SetAsync(next, token);
            if (!result.Ok) throw new InvalidOperationException($"听音模式已确认，对话感知未确认。{result.Error}");
        }, confirmed: state => first.Confirmed(state) && state.ConversationAwareness == (mode == 3));
    }

    private async void Reconnect_Click(object sender, RoutedEventArgs e)
    {
        if (!Reconnect.IsEnabled || _lastDevice is not { } last) return;
        await PerformAsync(async token =>
        {
            var available = await App.Controls.ListDevicesAsync(token);
            if (!available.Devices.Any(device => device.Path == last.Path))
                throw new InvalidOperationException("上次使用的耳机不可用，请先连接蓝牙。");
            Require(await App.Controls.ConnectAsync(last.Path, token));
        });
    }

    private async void StopDuck_Click(object sender, RoutedEventArgs e)
        => await PerformAsync(async token => Require(await App.Controls.SetDuckAsync(false, 0, token)));
}
