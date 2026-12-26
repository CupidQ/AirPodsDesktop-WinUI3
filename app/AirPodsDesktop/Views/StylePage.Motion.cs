using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{

    private void DemoEnter_Click(object sender, RoutedEventArgs e)
    {
        DemoName.Text = "设备已发现";
        DemoSymbol.Glyph = "\uE7F6";
        DemoDetails.Text = "预览数据 · 双耳佩戴";
        DemoLevel.Value = 80;
        MotionFx.Arrive(DemoCard, y: 12);
        MotionFx.Pop(Disc, 1.07f, 64);
        MotionFx.Arrive(DemoDetails, 130);
    }
}
