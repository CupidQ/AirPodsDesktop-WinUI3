using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class ControlPage
{

    private static string ModeName(int? mode) => mode switch
    {
        1 => "关闭", 2 => "主动降噪", 3 => "通透模式", 4 => "自适应", _ => "等待耳机回传"
    };

    private void UpdateModeCard(ControlSnapshot? old, ControlSnapshot state)
    {
        var mode = state.Phase == "connected" ? state.ListeningMode : null;
        ModeTitle.Text = ModeName(mode);
        if (old?.ListeningMode != mode)
        {
            MotionFx.Pop(ModeLogo, 1.09f);
            MotionFx.Arrive(ModeTitle, y: 7);
            MotionFx.Arrive(ModeHint, delay: 42, y: 5);
        }
        ModeHint.Text = mode switch
        {
            1 => "不使用主动降噪或通透处理。",
            2 => "减少周围环境噪声，留意道路和安全提示。",
            3 => "让你更容易听见周围环境声。",
            4 => "由耳机根据环境改变噪声控制。",
            _ => "请先连接控制通道，确认后才会显示当前状态。"
        };
        ModeIcon.Glyph = mode switch
        {
            1 => "\uE711", 2 => "\uE7F6", 3 => "\uE767", 4 => "\uE945", _ => "\uE9CE"
        };
    }
}
