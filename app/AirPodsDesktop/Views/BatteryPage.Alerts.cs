using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage
{
    private void ShowAlertOptions()
    {
        var limits = BatteryAlerts.Limits(App.Options);
        ShowQuietState();
        AlertSample.Text = "";
        AlertDisabled.Visibility = ManageAlerts.Visibility = Studio.Catalog.Enabled("notices") ?
            Visibility.Collapsed : Visibility.Visible;
        if (_loading)
        {
            LeftLine.SelectedIndex = Array.IndexOf(Lines, App.Options.LeftThreshold);
            RightLine.SelectedIndex = Array.IndexOf(Lines, App.Options.RightThreshold);
            BoxLine.SelectedIndex = Array.IndexOf(Lines, App.Options.BoxThreshold);
            ChargeTarget.SelectedIndex = App.Options.ChargeGoal / 10 - 5;
        }
        BoxLine.IsEnabled = App.Options.CaseAlert;
        GoalOptions.Visibility = App.Options.FullAlert ? Visibility.Visible : Visibility.Collapsed;
        ShowGoal(App.Core.GetState());
        Critical.IsEnabled = limits.Left > 10 || limits.Right > 10 || limits.Case > 10;
        WornOnly.IsEnabled = limits.Left > 0 || limits.Right > 0;
        FollowAll.IsEnabled = App.Options is not { LeftThreshold: -1, RightThreshold: -1, BoxThreshold: -1 };
        static string Text(int value) => value == 0 ? "关闭" : $"{value}%";
        LimitsText.Text = $"左耳 {Text(limits.Left)}   ·   右耳 {Text(limits.Right)}   ·   盒 {Text(limits.Case)}";
    }

    private static readonly int[] Lines = [-1, 0, 10, 20, 30, 40, 50];

    private void SetupThresholds()
    {
        ChargeTarget.ItemsSource = Enumerable.Range(5, 6).Select(i => $"{i * 10}%").ToArray();
        string[] items = Lines.Select(x => x switch { -1 => "使用默认值", 0 => "不提醒", _ => $"{x}%" }).ToArray();
        foreach (ComboBox box in new[] { LeftLine, RightLine, BoxLine })
        {
            box.ItemsSource = items;
            box.SelectionChanged += LineChanged;
        }
    }

    private void LineChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || sender is not ComboBox { SelectedIndex: >= 0 } box) return;
        int value = Lines[box.SelectedIndex];
        var p = App.Options;
        if (box == LeftLine) SaveDesktop(p with { LeftThreshold = value });
        else if (box == RightLine) SaveDesktop(p with { RightThreshold = value });
        else SaveDesktop(p with { BoxThreshold = value });
    }

    private void FollowAll_Click(object sender, RoutedEventArgs e)
    {
        SaveDesktop(App.Options with { LeftThreshold = -1, RightThreshold = -1, BoxThreshold = -1 });
        LoadSettings();
    }

    private void Goal_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ChargeTarget.SelectedIndex >= 0)
            SaveDesktop(App.Options with { ChargeGoal = 50 + ChargeTarget.SelectedIndex * 10 });
    }

    private void ShowGoal(DeviceInfo? info)
    {
        if (!App.Options.FullAlert) return;
        var next = BatteryAlerts.Progress(info, App.Options.ChargeGoal);
        if (GoalStatus.Text != next) GoalStatus.Text = next;
    }

    private void ManageAlerts_Click(object sender, RoutedEventArgs e) =>
        (App.MainWindow as MainWindow)?.SelectPage("Components");

    private void TryAlert_Click(object sender, RoutedEventArgs e)
    {
        var demo = new DeviceInfo(0, "示例", new(10, false, true), new(20, false, false), new(30, false, false, false), -50);
        var text = new BatteryAlerts().Check(demo, App.Options);
        AlertSample.Text = "示例 · 左耳佩戴 10%，右耳取下 20%，盒 30%\n" +
            (text == null ? "没有部件触发低电量线" : $"触发部件  ·  {text}") + "\n只模拟阈值，不发送通知。";
    }
}
