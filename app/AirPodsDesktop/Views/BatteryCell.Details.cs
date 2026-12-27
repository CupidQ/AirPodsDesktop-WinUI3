using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryCell
{
    private Flyout? _details;
    private TextBlock? _readout;
    private TextBlock? _rule;

    private TextBlock? _goal;

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_reading is not { } cell || _details != null) return;
        var content = new StackPanel { Spacing = _compact ? 7 : 10, MaxWidth = _compact ? 230 : 280 };
        var popup = new Flyout { Content = _compact ? new ScrollViewer
        {
            Content = content,
            MaxHeight = Math.Max(90, (XamlRoot?.Size.Height ?? 240) - 72),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        } : content };
        _details = popup;
        _readout = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 18,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        };
        _rule = new TextBlock { Style = (Style)Application.Current.Resources["SecondaryTextStyle"] };
        content.Children.Add(_readout);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(_readout, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        content.Children.Add(_rule);
        _goal = new TextBlock { TextWrapping = TextWrapping.Wrap };
        content.Children.Add(_goal);
        RefreshDetails(cell);
        if (Catalog.Enabled("trend") && App.History.HasLiveSample)
        {
            var summary = BatteryReading.Recent(cell.Kind, App.History.Samples, DateTimeOffset.Now);
            content.Children.Add(new TextBlock { Text = $"打开时  ·  {summary}", TextWrapping = TextWrapping.Wrap });
        }
        if (Catalog.Enabled("trend"))
        {
            var trend = new Button { Content = "查看" + cell.Name + "趋势", HorizontalAlignment = HorizontalAlignment.Stretch };
            trend.Click += (_, _) =>
            {
                popup.Hide();
                (App.MainWindow as MainWindow)?.ShowCellTrend(cell.Kind);
            };
            content.Children.Add(trend);
        }
        var settings = new Button { Content = "调整电量提醒", HorizontalAlignment = HorizontalAlignment.Stretch };
        settings.Click += (_, _) =>
        {
            popup.Hide();
            (App.MainWindow as MainWindow)?.ShowPreferences(1);
        };
        content.Children.Add(settings);
        var copy = new HyperlinkButton { Content = "复制这项读数" };
        copy.Click += (_, _) =>
        {
            if (_reading is not { } latest) return;
            try
            {
                var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
                data.SetText(latest.AccessibleLabel);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
                copy.Content = "已复制当前读数";
            }
            catch (System.Runtime.InteropServices.COMException) { copy.Content = "剪贴板繁忙，请重试"; }
        };
        content.Children.Add(copy);
        popup.Closed += (_, _) =>
        {
            if (_details != popup) return;
            _details = null;
            _readout = _rule = _goal = null;
        };
        popup.ShowAt(Surface);
    }

    private void RefreshDetails(BatteryReading cell)
    {
        if (_readout == null || _rule == null) return;
        _readout.Text = $"{cell.Name}  {cell.Level}  ·  {cell.State}";
        string state = !Catalog.Enabled("notices") ? "通知组件已关闭" :
            App.MainWindow is MainWindow window && window.QuietReason() != QuietHours.Reason.None
                ? "免打扰中" : "";
        _rule.Text = cell.WarningRule(App.Options) + (state.Length == 0 ? "" : "\n" + state);
        if (_goal == null) return;
        _goal.Visibility = cell.Kind != MetricKind.Case && App.Options.FullAlert && cell.Known
            ? Visibility.Visible : Visibility.Collapsed;
        _goal.Text = cell.Percent >= App.Options.ChargeGoal ? "这一侧已达到补电目标" :
            $"距 {App.Options.ChargeGoal}% 目标还差 {App.Options.ChargeGoal - cell.Percent} 个百分点";
    }
}
