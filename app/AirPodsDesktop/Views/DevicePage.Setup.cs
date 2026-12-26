using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;

namespace AirPodsDesktop.Views;

public sealed partial class DevicePage
{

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
        _guideStep = Math.Clamp(index, 0, GuideSteps.Length - 1);
        MotionFx.Pop(GuideIcon, 1.15f);
        MotionFx.Arrive(GuideTip, 40, y: 5);
        _guideEpoch++;
        var step = GuideSteps[_guideStep];
        GuideTitle.Text = $"{_guideStep + 1} / {GuideSteps.Length}    {step.Title}";
        GuideIcon.Glyph = step.Icon;
        GuideTip.Text = step.Hint;
        SetupProgress.Value = _guideStep + 1;
        SetupDetail.Text = "";
        GuideBack.IsEnabled = _guideStep > 0;
        GuideNext.Content = _guideStep == GuideSteps.Length - 1 ? "完成" : "继续";
    }

    private void GuideBack_Click(object sender, RoutedEventArgs e) => GuideAt(_guideStep - 1);
    private void GuideNext_Click(object sender, RoutedEventArgs e)
    {
        if (_guideStep == GuideSteps.Length - 1) Guide.IsExpanded = false;
        else GuideAt(_guideStep + 1);
    }
}
