using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage
{

    private readonly string?[] _checks = new string?[GuideSteps.Length];
    private int _guideStep;
    private int _guideEpoch;
    private static readonly (string Title, string Icon, string Hint)[] GuideSteps =
    [
        ("打开蓝牙", "\uE702", "在系统设置中开启蓝牙，让充电盒靠近电脑。"),
        ("完成配对", "\uE8D5", "让耳机进入配对状态，在 Windows 蓝牙设备中添加耳机。"),
        ("确认广播", "\uE83F", "打开盒盖或戴上耳机，等待电脑收到电量广播。"),
        ("确认声音", "\uE767", "请在 Windows 声音设置选择耳机作为输出。收到广播不代表声音已经切换。"),
        ("按需控制", "\uE713", "完成了！查看电量不需要额外驱动。仅进阶控制可能需要 MagicAAP。")
    ];

    private void GuideAt(int index)
    {
        if (GuideContent == null)
        {
            _ = FindName(nameof(GuideContent));
            StepJump.ItemsSource = GuideSteps.Select(x => x.Title).ToArray();
        }
        _guideStep = Math.Clamp(index, 0, GuideSteps.Length - 1);
        MotionFx.Pop(GuideIcon, 1.15f);
        MotionFx.Arrive(GuideTip, 40, y: 5);
        _guideEpoch++;
        var step = GuideSteps[_guideStep];
        GuideTitle.Text = $"{_guideStep + 1} / {GuideSteps.Length}    {step.Title}";
        GuideIcon.Glyph = step.Icon;
        GuideTip.Text = step.Hint;
        SetupProgress.Value = _guideStep + 1;
        SetupDetail.Text = _checks[_guideStep] is string last ? "上次检查  ·  " + last : "";
        CheckGuide.IsEnabled = true;
        Family.Visibility = _guideStep == 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_guideStep == 1) PairHint();
        RetryCheck.Visibility = _guideStep == 2 && !App.Core.IsScannerRunning ? Visibility.Visible : Visibility.Collapsed;
        JumpSetting.Content = _guideStep == 3 ? "打开声音设置" : "打开蓝牙设置";
        if (_guideStep == 4) JumpSetting.Content = "前往耳机控制";
        GuideBack.IsEnabled = _guideStep > 0;
        GuideNext.Content = _guideStep == GuideSteps.Length - 1 ? "完成" : "继续";
    }

    private void GuideBack_Click(object sender, RoutedEventArgs e) => GuideAt(_guideStep - 1);
    private void GuideNext_Click(object sender, RoutedEventArgs e)
    {
        if (_guideStep == GuideSteps.Length - 1) Guide.IsExpanded = false;
        else GuideAt(_guideStep + 1);
    }

    private async void CheckGuide_Click(object sender, RoutedEventArgs e)
    {
        var current = ++_guideEpoch;
        CheckGuide.IsEnabled = false;
        SetupDetail.Text = "正在检查…";
        try
        {
            string text = await CheckStepAsync(_guideStep);
            if (!IsLoaded || current != _guideEpoch) return;
            SetupDetail.Text = text;
            _checks[_guideStep] = text;
            MotionFx.Fade(SetupDetail);
        }
        catch (Exception ex)
        {
            if (current == _guideEpoch) SetupDetail.Text = $"无法确认，请在系统设置核对。{ex.Message}";
        }
        finally { if (current == _guideEpoch) CheckGuide.IsEnabled = true; }
    }

    private static async Task<string> CheckStepAsync(int step)
    {
        if (step == 0)
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync();
            if (adapter == null) return "未发现蓝牙适配器，或无权读取。";
            if (!adapter.IsLowEnergySupported) return "此适配器未报告支持低功耗蓝牙，可能无法读取电量。";
            var radio = await adapter.GetRadioAsync();
            return radio == null ? "无法读取蓝牙，请在设置中确认。" : $"蓝牙状态  ·  {radio.State}";
        }
        if (step == 1)
        {
            var paired = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true));
            var headsets = paired.Where(d => Headset(d.Name)).Select(d => d.Name).ToArray();
            return headsets.Length == 0 ? "未找到名称匹配的已配对耳机，改名后请手动核对。" :
                "已配对（按名称判断）\n" + string.Join("\n", headsets);
        }
        if (step == 2)
        {
            if (!App.Core.IsScannerRunning) return "当前已暂停扫描，请先启动。";
            var settings = App.Core.GetSettings();
            if (App.Core.GetState() == null && settings.BoundDeviceAddress != 0)
                return "当前锁定了广播地址。地址可能已随机变化，请在高级设置中核对后再解除。";
            if (App.Core.GetState() == null && settings.RssiMin > -80)
                return $"当前只接收至少 {settings.RssiMin} dBm 的强信号，可尝试调至均衡模式。";
            return App.Core.GetState() is { } device ? $"已收到 {device.ModelName} 广播，信号 {device.Rssi} dBm。" : "等待广播，请开合充电盒并靠近电脑。";
        }
        if (step == 3)
        {
            var id = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default);
            var items = await DeviceInformation.FindAllAsync(DeviceClass.AudioRender);
            var output = items.FirstOrDefault(x => x.Id == id);
            var voice = MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Communications);
            var roles = voice.Length > 0 && voice != id ? " 通话与媒体使用不同输出。" : "";
            return output == null ? "未找到默认输出。" : $"默认播放设备  ·  {output.Name}  " +
                (Headset(output.Name) ? "名称匹配，仍请确认实际声音。" : "请手动确认是否为目标耳机。") + roles;
        }
        if (step == 4)
        {
            var list = await App.Controls.ListDevicesAsync();
            return list.Devices.Length > 0 ? $"发现 {list.Devices.Length} 个 MagicAAP 接口，可前往耳机控制。" :
                "未发现可用的控制接口，不影响查看电量与使用系统播放器。";
        }
        return "请根据提示手动核对本步骤。";
    }

    private async void JumpSetting_Click(object sender, RoutedEventArgs e)
    {
        if (_guideStep == 4) { (App.MainWindow as MainWindow)?.SelectPage("Control"); return; }
        try
        {
            if (!await Windows.System.Launcher.LaunchUriAsync(new Uri(_guideStep == 3 ? "ms-settings:sound" : "ms-settings:bluetooth")))
                SetupDetail.Text = "请手动进入 Windows 设置核对。";
        }
        catch { SetupDetail.Text = "系统暂时无法打开设置，请手动进入。"; }
    }

    private static bool Headset(string name) =>
        name.Contains("AirPods", StringComparison.OrdinalIgnoreCase) || name.Contains("Beats", StringComparison.OrdinalIgnoreCase);

    private void Family_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded && _guideStep == 1) PairHint(); }
    private void PairHint()
    {
        GuideTip.Text = Family.SelectedIndex switch
        {
            0 => "将耳机放入盒内并开盖。按住背面设置按钮，白灯闪烁时松开并在电脑上添加。",
            1 => "耳机在盒内时开盖，轻点充电盒正面两次，白灯闪烁时在电脑上添加。",
            2 => "按住噪声控制按钮，白灯闪烁时松开，再从 Windows 添加耳机。",
            _ => "按照设备说明书进入配对状态，再从 Windows 的蓝牙与设备添加。"
        };
    }

    private void GuideScan_Click(object sender, RoutedEventArgs e)
    {
        if (!App.Core.IsScannerRunning) App.Core.StartScanner();
        SetupDetail.Text = "已请求开始扫描，请等待蓝牙状态更新。";
    }

    private void StepJump_Changed(object sender, SelectionChangedEventArgs e)
    {
        var at = StepJump.SelectedIndex;
        if (!IsLoaded || at < 0) return;
        StepJump.SelectedIndex = -1;
        GuideAt(at);
    }

    private void SummaryGuide_Click(object sender, RoutedEventArgs e)
    {
        SetupDetail.Text = string.Join(Environment.NewLine, GuideSteps.Select((step, i) =>
            $"{step.Title}   ·   {_checks[i] ?? "尚未检查"}"));
    }

    private void RestartGuide_Click(object sender, RoutedEventArgs e)
    {
        Array.Clear(_checks);
        GuideAt(0);
    }
}
