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
        ModeIcon.Glyph = mode switch
        {
            1 => "\uE711", 2 => "\uE7F6", 3 => "\uE767", 4 => "\uE945", _ => "\uE9CE"
        };
    }
}
