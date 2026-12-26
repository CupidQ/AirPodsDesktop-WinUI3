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

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_reading is not { } cell || _details != null) return;
        var content = new StackPanel { Spacing = 10, MaxWidth = 280 };
        var popup = new Flyout { Content = content };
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
        RefreshDetails(cell);
        var settings = new Button { Content = "调整电量提醒", HorizontalAlignment = HorizontalAlignment.Stretch };
        settings.Click += (_, _) =>
        {
            popup.Hide();
            (App.MainWindow as MainWindow)?.ShowPreferences(1);
        };
        content.Children.Add(settings);
        popup.Closed += (_, _) =>
        {
            if (_details != popup) return;
            _details = null;
            _readout = _rule = null;
        };
        popup.ShowAt(Surface);
    }

    private void RefreshDetails(BatteryReading cell)
    {
        if (_readout == null || _rule == null) return;
        _readout.Text = $"{cell.Name}  {cell.Level}  ·  {cell.State}";
        _rule.Text = cell.WarningRule(App.Options);
    }
}
