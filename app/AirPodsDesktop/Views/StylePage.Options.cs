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
            Header = Header(name, items), Content = panel, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(group, name);
        void Populate()
        {
            if (panel.Children.Count != 0) return;
            if (name == "启动") panel.Children.Add(new TextBlock
            {
                Text = "启动选项会在下次打开应用时应用。",
                Style = (Style)Application.Current.Resources["SecondaryTextStyle"]
            });
            Fill(panel, items);
            if (!filtering && items.Length > 1 && !items[0].Private)
            {
                var reset = new HyperlinkButton { Content = $"恢复{name}默认值" };
                reset.Click += (_, _) => ResetGroup(items);
                panel.Children.Add(reset);
            }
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
            var reset = new Button
            {
                Content = new FontIcon { Glyph = "\uE777", FontSize = 14 },
                Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
                Visibility = option.Modified(App.Options) && !option.Private ? Visibility.Visible : Visibility.Collapsed
            };
            var label = $"恢复{option.Title} · {option.Label(new())}";
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(reset, label);
            ToolTipService.SetToolTip(reset, label);
            reset.Click += (_, _) =>
            {
                Change(option, option.DefaultValue);
                if (ModifiedOnly.IsChecked != true && !Problem.IsOpen)
                {
                    if (editor is ComboBox box) box.SelectedIndex = option.DefaultValue;
                    if (editor is ToggleSwitch toggle) toggle.IsOn = option.DefaultValue == 1;
                    editor.Focus(FocusState.Keyboard);
                }
            };
            Grid.SetColumn(reset, 2);
            row.Children.Add(reset);
            void UpdateReset() => reset.Visibility = option.Modified(App.Options) && !option.Private
                ? Visibility.Visible : Visibility.Collapsed;
            row.Loaded += (_, _) => { App.OptionsChanged += UpdateReset; UpdateReset(); };
            row.Unloaded += (_, _) => App.OptionsChanged -= UpdateReset;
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
        if (Problem.IsOpen) return;
        StyleNotice.Visibility = Visibility.Visible;
        StyleNotice.Text = $"{option.Title}  ·  {option.Label(App.Options)}" +
            (option.Section == "启动" ? "，下次打开应用时生效" : "");
        if (ModifiedOnly.IsChecked == true && !option.Modified(App.Options))
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (!IsLoaded) return;
                Build();
                ModifiedOnly.Focus(FocusState.Keyboard);
            });
        }
    }

    private static FrameworkElement Header(string name, StyleOption[] items)
    {
        var line = new StackPanel { Spacing = 14, Orientation = Orientation.Horizontal };
        var icon = name switch
        {
            "启动" => "\uE768", "播放栏" => "\uE8D6", "设备面板" => "\uE7F6",
            "媒体隐私" => "\uE72E", "迷你视图" => "\uE8A7", _ => "\uE737"
        };
        line.Children.Add(new FontIcon { Glyph = icon, FontSize = 18 });
        var text = new StackPanel { Spacing = 3 };
        text.Children.Add(new TextBlock { Text = name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        var detail = new TextBlock { Style = (Style)Application.Current.Resources["SecondaryTextStyle"] };
        void Refresh()
        {
            int modified = items.Count(o => o.Modified(App.Options));
            detail.Text = modified == 0 ? "使用默认设置" : $"{modified} 项已修改";
        }
        detail.Loaded += (_, _) => { App.OptionsChanged += Refresh; Refresh(); };
        detail.Unloaded += (_, _) => App.OptionsChanged -= Refresh;
        text.Children.Add(detail);
        line.Children.Add(text);
        return line;
    }

    private async void ResetGroup(StyleOption[] items)
    {
        try
        {
            var changed = items.Where(o => o.Modified(App.Options)).ToArray();
            if (changed.Length == 0) return;
            var details = string.Join("\n", changed.Select(o => $"{o.Title}  ·  {o.Label(App.Options)} → {o.Label(new())}"));
            if (!await ConfirmSettings($"恢复{items[0].Section}？", details) || !IsLoaded) return;
            Save(StyleOption.Restore(App.Options, new(), changed));
            Build();
        }
        catch (Exception ex) { Problem.Message = ex.Message; Problem.IsOpen = true; }
    }
}
