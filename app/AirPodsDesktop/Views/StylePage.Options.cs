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
            Fill(panel, items);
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

    private void Fill(StackPanel panel, StyleOption[] items)
    {
        foreach (var option in items)
        {
            int value = option.Read(App.Options);
            var row = new Grid { ColumnSpacing = 10, RowSpacing = 6 };
            row.ColumnDefinitions.Add(new());
            row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            row.RowDefinitions.Add(new() { Height = GridLength.Auto });
            row.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var title = new TextBlock
            {
                Text = option.Title, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(title);
            Control editor;
            if (option.Choices is { } values)
            {
                var box = new ComboBox { ItemsSource = values, SelectedIndex = value, MinWidth = 144 };
                box.SelectionChanged += (_, _) =>
                {
                    if (box.SelectedIndex >= 0) Change(option, box.SelectedIndex);
                };
                editor = box;
            }
            else
            {
                var toggle = new ToggleSwitch { IsOn = value == 1, OnContent = "", OffContent = "", MinWidth = 48 };
                toggle.Toggled += (_, _) => Change(option, toggle.IsOn ? 1 : 0);
                editor = toggle;
            }
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(editor, option.Title);
            Grid.SetColumn(editor, 1);
            row.Children.Add(editor);
            row.SizeChanged += (_, args) =>
            {
                bool compact = args.NewSize.Width < 410 && option.Choices != null;
                Grid.SetColumn(editor, compact ? 0 : 1);
                Grid.SetRow(editor, compact ? 1 : 0);
                Grid.SetColumnSpan(editor, compact ? 2 : 1);
                Grid.SetColumnSpan(title, compact ? 2 : 1);
                editor.HorizontalAlignment = compact ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
            };
            panel.Children.Add(row);
        }
    }

    private void Change(StyleOption option, int value)
    {
        if (option.Read(App.Options) == value) return;
        Save(option.Change(App.Options, value));
        if (ModifiedOnly.IsChecked == true) DispatcherQueue.TryEnqueue(Build);
    }
}
