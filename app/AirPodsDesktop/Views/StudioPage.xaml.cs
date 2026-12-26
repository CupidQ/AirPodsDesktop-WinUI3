using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StudioPage : Page
{
    private ToolTarget? _pending;
    private static string? _lastKey;
    private static readonly List<string> Recent = [];
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(5) };
    private DateTimeOffset? _completed;
    private string? _last;
    private int _revision;

    public StudioPage()
    {
        InitializeComponent();
        Graph.SizeChanged += (_, _) =>
        {
            if (_chartRows.Length < 2 || Chart.Visibility != Visibility.Visible) return;
            var index = CursorPoint.Value;
            DrawChart(_chartRows);
            CursorPoint.Value = index;
            ShowPoint();
        };
        var find = new Microsoft.UI.Xaml.Input.KeyboardAccelerator
        {
            Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control
        };
        find.Invoked += (_, args) =>
        {
            args.Handled = true;
            _showList = true;
            LayoutTools();
            Keyword.Focus(FocusState.Keyboard);
            Keyword.SelectAll();
        };
        KeyboardAccelerators.Add(find);
        Loaded += (_, _) =>
        {
            var previous = _lastKey;
            Section.ItemsSource = new[] { ToolIndex.Common, ToolIndex.All, ToolIndex.Pinned, ToolIndex.Recent }.Concat(Catalog.Items.Select(i => i.Group).Distinct()).ToArray();
            Section.SelectedIndex = 0;
            Populate();
            Describe(reset: true);
            if (_pending is { } target) Open(target);
            else if (previous != null && Catalog.Available(previous))
            {
                if (!Library.Items.OfType<Tool>().Any(t => t.Key == previous)) Section.SelectedItem = ToolIndex.All;
                Library.SelectedItem = Library.Items.OfType<Tool>().FirstOrDefault(t => t.Key == previous);
            }
        };
        Unloaded += (_, _) =>
        {
            _revision++;
            _refresh.Stop();
            _pending = null;
            _last = null;
            _chartRows = [];
            PlotLayer.Children.Clear();
            Result.Text = Delta.Text = PointLabel.Text = "";
        };
        _refresh.Tick += async (_, _) =>
        {
            if (Live.IsOn && IsLoaded) await RunSelected(automatic: true);
        };
    }

    private bool _reloading;
    private string? _selectedKey;

    private void Populate()
    {
        var tools = ToolIndex.Filter(Catalog.Items, Section.SelectedItem as string, Keyword.Text,
            App.Options.PinnedTools, Recent, SafeOnly.IsChecked, Alphabetical.IsChecked);
        var selected = (Library.SelectedItem as Tool)?.Key;
        _reloading = true;
        Library.ItemsSource = tools;
        int batchSize = ToolIndex.Batch(tools).Length;
        Batch.IsEnabled = batchSize > 0;
        Batch.Content = batchSize == 0 ? "批量检查" : $"检查 {batchSize} 项";
        NoMatches.Visibility = tools.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        BrowseAll.Visibility = Section.SelectedItem as string == ToolIndex.Common && string.IsNullOrWhiteSpace(Keyword.Text) ? Visibility.Visible : Visibility.Collapsed;
        ListLabel.Text = Section.SelectedItem as string == ToolIndex.Common
            ? string.IsNullOrWhiteSpace(Keyword.Text)
                ? $"常用 {tools.Length} 项 · 搜索全部 {Catalog.Items.Count} 项"
                : $"全部工具中找到 {tools.Length} 项"
            : $"共 {tools.Length} 项 · 选中后按 Enter 运行";
        Library.SelectedItem = tools.FirstOrDefault(t => t.Key == selected) ?? tools.FirstOrDefault();
        _reloading = false;
        if (Library.SelectedItem != null) Library.ScrollIntoView(Library.SelectedItem);
        Describe();
    }

    private void BrowseAll_Click(object sender, RoutedEventArgs e)
    {
        Section.SelectedItem = ToolIndex.All;
        Library.Focus(FocusState.Keyboard);
    }

    private void Selected(object sender, SelectionChangedEventArgs args)
    {
        if (!_reloading) Describe();
    }

    private void Describe(bool reset = false)
    {
        var item = Library.SelectedItem as Tool;
        Pin.Content = item != null && App.Options.PinnedTools.Contains(item.Key) ? "取消收藏" : "收藏";
        if (!reset && item != null && item.Key == _selectedKey) return;
        _selectedKey = item?.Key;
        _revision++;
        if (item != null) _lastKey = item.Key;
        GroupBadge.Text = item?.Group ?? "";
        Heading.Text = item?.Name ?? "未找到工具";
        Interval.Visibility = item != null && Catalog.UsesSamples(item) ? Visibility.Visible : Visibility.Collapsed;
        Interval.SelectedIndex = Catalog.WindowSeconds switch { 30 => 0, 1800 => 2, 7200 => 3, _ => 1 };
        Hint.Text = item?.Hint ?? ((Section.SelectedItem as string) switch
        {
            ToolIndex.Pinned => "收藏夹里还没有可用工具。选择工具后按「收藏」，停用的工具会暂时隐藏。",
            ToolIndex.Recent => "最近运行仅保存在本次使用中。试试常用检查。",
            _ => "请尝试其他关键词，或重置筛选条件。"
        });
        Run.IsEnabled = item != null;
        Batch.IsEnabled = ToolIndex.Batch(Library.Items.OfType<Tool>()).Length > 0;
        Cancel.Visibility = Running.Visibility = Visibility.Collapsed;
        Pin.IsEnabled = item != null;
        _chartRows = [];
        PlotLayer.Children.Clear();
        Chart.Visibility = Visibility.Collapsed;
        ResultTime.Visibility = Visibility.Collapsed;
        _last = null;
        _completed = null;
        KeepBaseline.IsEnabled = false;
        KeepBaseline.IsChecked = false;
        Changes.Visibility = Visibility.Collapsed;
        Live.IsOn = false;
        Live.IsEnabled = item?.CanRefresh == true;
        Result.Text = "";
    }

    private void Keyword_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) Populate();
    }

    private void Section_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (IsLoaded) Populate();
    }

    internal void Open(ToolTarget target)
    {
        if (!IsLoaded) { _pending = target; return; }
        _pending = null;
        Keyword.Text = "";
        if (target.Group is { } section)
        {
            Section.SelectedItem = section;
            _showList = true;
            LayoutTools();
            return;
        }
        if (target.Key is not { } key) return;
        SafeOnly.IsChecked = false;
        Section.SelectedItem = ToolIndex.All;
        Keyword.Text = "";
        Populate();
        Library.SelectedItem = Library.Items.OfType<Tool>().FirstOrDefault(t => t.Key == key);
        if (Library.SelectedItem == null)
        {
            Hint.Text = "该工具暂不可用，请在组件中检查启用状态。";
            _showList = true;
        }
        else _showList = false;
        LayoutTools();
        if (Library.SelectedItem != null) Library.ScrollIntoView(Library.SelectedItem);
        Scroller.ChangeView(null, 0, null, true);
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (Library.SelectedItem is not Tool item) return;
        var pins = App.Options.PinnedTools.ToList();
        if (!pins.Remove(item.Key)) pins.Insert(0, item.Key);
        try
        {
            App.SaveOptions(App.Options with { PinnedTools = pins.ToArray() });
            Populate();
            if (Library.Items.Contains(item)) Library.SelectedItem = item;
        }
        catch { Result.Text = "无法保存收藏，请检查配置目录权限。"; }
    }

    private void Interval_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (Interval.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out var seconds) &&
            Catalog.WindowSeconds != seconds)
        {
            Catalog.WindowSeconds = seconds;
            Describe(reset: true);
        }
    }

    private bool _compact;
    private bool _showList;
    private void Desk_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _compact = e.NewSize.Width < 620;
        LayoutTools();
    }

    private void PaneToggle_Click(object sender, RoutedEventArgs e)
    {
        _showList = !_showList;
        LayoutTools();
    }

    private void LayoutTools()
    {
        PaneToggle.Visibility = _compact ? Visibility.Visible : Visibility.Collapsed;
        PaneToggle.Content = _showList ? "查看结果" : "选择工具";
        Desk.ColumnDefinitions[0].Width = _compact ? new GridLength(0) : new GridLength(244);
        Desk.ColumnSpacing = _compact ? 0 : 16;
        Grid.SetColumnSpan(ToolsPane, _compact ? 2 : 1);
        ToolsPane.Visibility = !_compact || _showList ? Visibility.Visible : Visibility.Collapsed;
        Scroller.Visibility = _compact && _showList ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Library_Click(object sender, ItemClickEventArgs e)
    {
        if (_compact) { _showList = false; LayoutTools(); }
        Scroller.ChangeView(null, 0, null, true);
    }

    private void Filter_Click(object sender, RoutedEventArgs e) => Populate();

    private void ClearFilter_Click(object sender, RoutedEventArgs e)
    {
        SafeOnly.IsChecked = Alphabetical.IsChecked = false;
        Section.SelectedIndex = 0;
        Keyword.Text = "";
        Populate();
    }

    private void MoveBy(int amount)
    {
        if (Library.Items.Count == 0) return;
        Library.SelectedIndex = (Library.SelectedIndex + amount + Library.Items.Count) % Library.Items.Count;
        Library.ScrollIntoView(Library.SelectedItem);
        Scroller.ChangeView(null, 0, null, true);
    }
    private void Next_Click(object sender, RoutedEventArgs e) => MoveBy(1);
    private void Previous_Click(object sender, RoutedEventArgs e) => MoveBy(-1);

    private void Rate_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (sender is not ComboBox box) return;
        var seconds = box.SelectedIndex switch { 0 => 2, 2 => 30, _ => 5 };
        _refresh.Interval = TimeSpan.FromSeconds(seconds);
        Live.OnContent = $"每 {seconds} 秒更新";
    }
}
