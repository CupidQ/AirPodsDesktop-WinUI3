using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage
{
    private void ShowAlertOptions()
    {
        var limits = BatteryAlerts.Limits(App.Options);
        if (_loading)
        {
            LeftLine.SelectedIndex = Array.IndexOf(Lines, App.Options.LeftThreshold);
            RightLine.SelectedIndex = Array.IndexOf(Lines, App.Options.RightThreshold);
            BoxLine.SelectedIndex = Array.IndexOf(Lines, App.Options.BoxThreshold);
        }
        BoxLine.IsEnabled = App.Options.CaseAlert;
        Critical.IsEnabled = limits.Left > 10 || limits.Right > 10 || limits.Case > 10;
        WornOnly.IsEnabled = limits.Left > 0 || limits.Right > 0;
        FollowAll.IsEnabled = App.Options is not { LeftThreshold: -1, RightThreshold: -1, BoxThreshold: -1 };
        static string Text(int value) => value == 0 ? "关闭" : $"{value}%";
        LimitsText.Text = $"左耳 {Text(limits.Left)}   ·   右耳 {Text(limits.Right)}   ·   盒 {Text(limits.Case)}";
    }

    private static readonly int[] Lines = [-1, 0, 10, 20, 30, 40, 50];

    private void SetupThresholds()
    {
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
}
