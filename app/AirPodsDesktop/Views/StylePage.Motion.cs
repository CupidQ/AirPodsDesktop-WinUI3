using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{

    private void DemoEnter_Click(object sender, RoutedEventArgs e)
    {
        PairDemo.Visibility = Visibility.Collapsed;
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
        MotionStatus.Text = MotionFx.Status;
        var plan = new MotionPlan(App.Options);
        MotionTiming.Text = !MotionFx.Enabled ? "按最终状态直接显示" :
            $"入场 {plan.Duration(plan.Travel == 0 ? 220 : 340).TotalMilliseconds:0} 毫秒  ·  " +
            (App.Options.NoDelay ? "同步显示" : $"分段延时 {plan.Delay(126).TotalMilliseconds:0} 毫秒");
    }
    private void SplitDemo_Click(SplitButton sender, SplitButtonClickEventArgs args) => DemoEnter_Click(sender, new RoutedEventArgs());

    private void DemoCharge_Click(object sender, RoutedEventArgs e)
    {
        PairDemo.Visibility = Visibility.Collapsed;
        DemoSymbol.Glyph = "\uE945";
        DemoName.Text = "充电完成";
        DemoDetails.Text = "预览数据 · 100%";
        DemoLevel.Value = 100;
        MotionFx.Arrive(DemoDetails, y: 7);
        MotionFx.Pop(Disc, 1.075f, 65);
    }

    private void DemoPaused_Click(object sender, RoutedEventArgs e)
    {
        PairDemo.Visibility = Visibility.Collapsed;
        var pause = DemoName.Text != "已暂停";
        DemoSymbol.Glyph = pause ? "\uE769" : "\uE768";
        DemoName.Text = pause ? "已暂停" : "正在播放";
        DemoDetails.Text = "仅预览 · 不改变系统播放状态";
        DemoLevel.Value = 56;
        MotionFx.Pop(Disc, pause ? .965f : 1.038f);
        MotionFx.Arrive(DemoName, y: 6);
        MotionFx.Arrive(DemoDetails, 48, y: 5);
    }

    private void DemoLow_Click(object sender, RoutedEventArgs e)
    {
        PairDemo.Visibility = Visibility.Collapsed;
        DemoSymbol.Glyph = "\uE7BA";
        DemoName.Text = "电量偏低";
        DemoDetails.Text = "预览数据 · 10%";
        DemoLevel.Value = 10;
        MotionFx.Arrive(DemoCard, y: -8);
        MotionFx.Arrive(DemoDetails, y: -7);
    }

    private void PresetMotion(DesktopPreferences p)
    {
        Save(p);
        if (Problem.IsOpen) return;
        Build();
        DemoEnter_Click(this, new RoutedEventArgs());
    }

    private void MotionLow_Click(object sender, RoutedEventArgs e) =>
        PresetMotion(App.Options with { Motion = 1, MotionSpeed = 1, Travel = 2, NoPulse = true, NoDelay = true, FadeLevel = 1, StaticBattery = true, StaticCover = true, StaticSignal = true, StaticMini = true, Elastic = false });

    private void MotionQuick_Click(object sender, RoutedEventArgs e) =>
        PresetMotion(App.Options with { Motion = 3, MotionSpeed = 1, Travel = 1, NoPulse = false, NoDelay = true, FadeLevel = 1, Easing = 0, StaticBattery = false, StaticCover = false, StaticSignal = true, StaticMini = true, Elastic = false });

    private void MotionDelicate_Click(object sender, RoutedEventArgs e) =>
        PresetMotion(App.Options with { Motion = 0, MotionSpeed = 2, Travel = 0, NoPulse = false, NoDelay = false, FadeLevel = 0, Easing = 1, Elastic = true, StaticBattery = false, StaticCover = false, StaticSignal = false, StaticMini = false });

    private void MotionDefault_Click(object sender, RoutedEventArgs e) =>
        PresetMotion(App.Options with { Motion = 0, MotionSpeed = 0, Travel = 0, NoPulse = false, NoDelay = false, FadeLevel = 0, Easing = 0, Elastic = false, StaticBattery = false, StaticCover = false, StaticSignal = false, StaticMini = false });

    private void RefreshMotion()
    {
        ShowMotionStatus();
        ShowSummary();
    }

    private void MotionOff_Click(object sender, RoutedEventArgs e) =>
        PresetMotion(App.Options with { Motion = 2 });

    private void DemoPair_Click(object sender, RoutedEventArgs e)
    {
        DemoEnter_Click(this, e);
        PairDemo.Visibility = Visibility.Visible;
        MotionFx.Arrive(LeftDemo, 50, y: 8, x: -5);
        MotionFx.Arrive(RightDemo, 126, y: 8, x: 5);
    }

    private void DemoBack_Click(object sender, RoutedEventArgs e)
    {
        PairDemo.Visibility = Visibility.Collapsed;
        DemoSymbol.Glyph = "\uE72B";
        DemoName.Text = "返回上一页";
        DemoDetails.Text = "预览切页方向，不改变导航历史";
        MotionFx.PageEntry(DemoCard, back: true, preview: true);
    }
}
