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

    private void ShowMotionStatus()
    {
        MotionStatus.Text = !Studio.Catalog.Enabled("motion") ? "动态反馈组件已关闭"
            : App.Options.Motion == 2 ? "应用已选择静态显示"
            : MotionFx.Enabled ? "动画已开启" : "Windows 动画或高对比度设置已停用动效";
    }
    private void SplitDemo_Click(SplitButton sender, SplitButtonClickEventArgs args) => DemoEnter_Click(sender, new RoutedEventArgs());

    private void DemoCharge_Click(object sender, RoutedEventArgs e)
    {
        DemoSymbol.Glyph = "\uE945";
        DemoName.Text = "充电完成";
        DemoDetails.Text = "预览数据 · 100%";
        DemoLevel.Value = 100;
        MotionFx.Arrive(DemoDetails, y: 7);
        MotionFx.Pop(Disc, 1.075f, 65);
    }
}
