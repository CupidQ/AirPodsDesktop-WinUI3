using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class ComponentsPage
{
    private string? _focusId;
    private readonly HashSet<string> _expanded = [];

    private bool Filtering => !string.IsNullOrWhiteSpace(Find.Text) || StateFilter.SelectedIndex > 0;

    private Expander CreateSection(string name, Module[] entries)
    {
        var section = new Expander
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Header = $"{name}     {entries.Count(m => m.Enabled)} / {entries.Length}",
        };
        var list = new StackPanel { Spacing = 14 };
        section.Content = list;
        void Show()
        {
            if (list.Children.Count > 0) return;
            if (!Filtering && entries.Length > 1)
            {
                var groupActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                foreach (bool enable in new[] { true, false })
                {
                    var action = new Button { Content = enable ? "启用本组" : "关闭本组" };
                    action.Click += (_, _) => Apply(ModulePolicy.ChangeGroup(App.Options.DisabledModules,
                        entries.Select(m => m.Id), enable));
                    groupActions.Children.Add(action);
                }
                list.Children.Add(groupActions);
            }
            foreach (var item in entries) list.Children.Add(CreateRow(item));
        }
        section.Expanding += (_, _) =>
        {
            if (!Filtering) _expanded.Add(name);
            Show();
        };
        section.Collapsed += (_, _) =>
        {
            if (!Filtering) _expanded.Remove(name);
            list.Children.Clear();
        };
        if (_expanded.Contains(name) || Filtering)
        {
            Show();
            section.IsExpanded = true;
        }
        return section;
    }

    private FrameworkElement CreateRow(Module m)
    {
        var body = new StackPanel { Spacing = 5 };
        var toggle = new ToggleSwitch
        {
            IsOn = !App.Options.DisabledModules.Contains(m.Id),
            OnContent = m.Suspended ? "已暂停" : "开启",
            OffContent = "关闭"
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, m.Name);
        if (_focusId == m.Id)
        {
            _focusId = null;
            toggle.Loaded += (_, _) => toggle.Focus(FocusState.Keyboard);
        }
        toggle.Toggled += (_, _) =>
        {
            var off = App.Options.DisabledModules.ToHashSet();
            if (toggle.IsOn) off.Remove(m.Id);
            else off.Add(m.Id);
            _focusId = m.Id;
            Apply(off, batch: false);
        };
        var line = new Grid { ColumnSpacing = 6 };
        line.ColumnDefinitions.Add(new());
        line.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var title = new TextBlock
        {
            Text = m.Name, TextWrapping = TextWrapping.Wrap,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
        };
        line.Children.Add(title);
        Grid.SetColumn(toggle, 1);
        line.Children.Add(toggle);
        body.Children.Add(line);
        body.Children.Add(new TextBlock { Text = m.Detail, Style = (Style)Application.Current.Resources["SecondaryTextStyle"] });
        if (m.Samples) body.Children.Add(new TextBlock { Text = "使用共享采样", FontSize = 12 });
        if (m.Pins > 0) body.Children.Add(new TextBlock { Text = $"{m.Pins} 项收藏" + (m.Enabled ? "" : "已暂时隐藏") });
        foreach (var id in m.Missing)
        {
            var parent = Catalog.Modules.First(item => item.Id == id);
            var follow = new HyperlinkButton { Content = $"查看依赖项 · {parent.Name}" };
            follow.Click += (_, _) =>
            {
                _expanded.Add(parent.Category);
                StateFilter.SelectedIndex = 0;
                Find.Text = parent.Name;
                _focusId = parent.Id;
                Render();
            };
            body.Children.Add(follow);
        }
        if (m.Enabled && m.Tools != null)
        {
            var open = new HyperlinkButton { Content = "浏览工具" };
            open.Click += (_, _) => (App.MainWindow as MainWindow)?.OpenTool(new(Group: m.Name));
            body.Children.Add(open);
        }
        return body;
    }
}
