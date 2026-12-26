using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{
    private readonly HashSet<string> _open = [];

    private Expander MakeGroup(string name, StyleOption[] items, bool filtering)
    {
        var panel = new StackPanel { Spacing = 12 };
        var group = new Expander
        {
            Header = name, Content = panel, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        void Populate()
        {
            if (panel.Children.Count != 0) return;
            _panel = panel;
            Fill(items);
        }
        group.Expanding += (_, _) =>
        {
            if (!filtering) _open.Add(name);
            Populate();
        };
        group.Collapsed += (_, _) =>
        {
            if (!filtering) _open.Remove(name);
            panel.Children.Clear();
        };
        if (filtering || _open.Contains(name))
        {
            Populate();
            group.IsExpanded = true;
        }
        return group;
    }
}
