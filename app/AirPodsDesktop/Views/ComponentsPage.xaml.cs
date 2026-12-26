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
        Collection.Text = Catalog.NeedsSamples ? "分析组件共享一份采样，仅在本次使用记录开启时采集。" : "已暂停分析采样，保留已有记录。";
        Total.Text = $"已启用 {Catalog.Modules.Count(m => m.Enabled)} / {Catalog.Modules.Count}";
        Cards.Children.Clear();
        var modules = Catalog.Modules.AsEnumerable();
        modules = modules.Where(m => (m.Name + m.Detail).Contains(Find.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        modules = modules.Where(m => StateFilter.SelectedIndex switch { 1 => m.Enabled, 2 => !m.Enabled, 3 => m.Samples, _ => true });
        if (!modules.Any()) Cards.Children.Add(new TextBlock { Text = "没有符合条件的组件" });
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
            if (m.Samples) body.Children.Add(new TextBlock { Text = "使用共享采样", FontSize = 12 });
            var pins = App.Options.PinnedTools.Count(key => key.StartsWith(m.Name + " · ", StringComparison.Ordinal));
            if (pins > 0) body.Children.Add(new TextBlock { Text = $"{pins} 项收藏" + (m.Enabled ? "" : "已暂时隐藏") });
            if (m.Enabled && m.Tools != null)
            {
                var open = new HyperlinkButton { Content = "浏览工具" };
                open.Click += (_, _) =>
                {
                    StudioPage.RequestedGroup = m.Name;
                    (App.MainWindow as MainWindow)?.SelectPage("Studio");
                };
                body.Children.Add(open);
            }
            Cards.Children.Add(new Border { Child = body, Style = (Style)Application.Current.Resources["BatteryTileStyle"] });
        }
    }

    private string[]? _previous;
    private void Apply(IEnumerable<string> disabled)
    {
        try
        {
            var previous = App.Options.DisabledModules;
            App.SaveOptions(App.Options with { DisabledModules = disabled.Distinct().Order().ToArray() });
            _previous = previous;
            Undo.IsEnabled = true;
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

    private void Find_Changed(object sender, TextChangedEventArgs e) { if (IsLoaded) Render(); }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded) Render(); }

    private void EnableAll_Click(object sender, RoutedEventArgs e) => Apply([]);

    private void PauseAnalysis_Click(object sender, RoutedEventArgs e) => Apply(App.Options.DisabledModules.Concat(Catalog.Modules.Where(m => m.Samples).Select(m => m.Id)));

    private void Pinned_Click(object sender, RoutedEventArgs e) => Apply(Catalog.Modules.Where(m => m.Tools != null && !App.Options.PinnedTools.Any(k => k.StartsWith(m.Name + " · ", StringComparison.Ordinal))).Select(m => m.Id).Concat(Catalog.Modules.Where(m => m.Tools == null && !m.Enabled).Select(m=>m.Id)));

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_previous != null) Apply(_previous);
    }

    private void CoreOnly_Click(object sender, RoutedEventArgs e) => Apply(Catalog.Modules.Select(m => m.Id));
}
