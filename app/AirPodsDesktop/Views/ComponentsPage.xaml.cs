using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class ComponentsPage : Page
{
    public ComponentsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Render();
    }

    private void Render()
    {
        Cards.Children.Clear();
        var modules = Catalog.Modules.AsEnumerable();
        foreach (var m in modules)
        {
            var body = new StackPanel { Spacing = 6 };
            var toggle = new ToggleSwitch { Header = m.Name, IsOn = m.Enabled, OnContent = "已启用", OffContent = "已关闭" };
            toggle.Toggled += (_, _) =>
            {
                var off = App.Options.DisabledModules.ToHashSet();
                if (toggle.IsOn) off.Remove(m.Id);
                else off.Add(m.Id);
                Apply(off);
            };
            body.Children.Add(toggle);
            body.Children.Add(new TextBlock { Text = m.Detail, Style = (Style)Application.Current.Resources["SecondaryTextStyle"] });
            Cards.Children.Add(new Border { Child = body, Style = (Style)Application.Current.Resources["BatteryTileStyle"] });
        }
    }

    private void Apply(IEnumerable<string> disabled)
    {
        try
        {
            App.SaveOptions(App.Options with { DisabledModules = disabled.Distinct().Order().ToArray() });
            Feedback.IsOpen = false;
        }
        catch (Exception ex)
        {
            Feedback.Severity = InfoBarSeverity.Error;
            Feedback.Message = ex.Message;
            Feedback.IsOpen = true;
        }
        DispatcherQueue.TryEnqueue(Render);
    }
}
