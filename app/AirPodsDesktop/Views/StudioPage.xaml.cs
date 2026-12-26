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
            if (_pending is { } target) Open(target);
            else if (previous != null && Catalog.Available(previous))
            {
                if (!Library.Items.OfType<Tool>().Any(t => t.Key == previous)) Section.SelectedItem = ToolIndex.All;
                Library.SelectedItem = Library.Items.OfType<Tool>().FirstOrDefault(t => t.Key == previous);
            }
        };
        Unloaded += (_, _) => { _revision++; _refresh.Stop(); };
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

    private async void Run_Click(object sender, RoutedEventArgs args) => await RunSelected();

    private async Task RunSelected(bool automatic = false)
    {
        if (!Run.IsEnabled || Library.SelectedItem is not Tool item || !Catalog.Available(item.Key)) return;
        if (automatic && (!item.CanRefresh || App.MainWindow?.AppWindow.IsVisible != true)) return;
        if (!automatic)
        {
            _showList = false;
            LayoutTools();
        }
        Heading.Text = item.Name;
        GroupBadge.Text = item.Group;
        int revision = ++_revision;
        Run.IsEnabled = Batch.IsEnabled = false;
        Cancel.Visibility = Running.Visibility = automatic ? Visibility.Collapsed : Visibility.Visible;
        if (!automatic) _completed = null;
        if (!automatic) Result.Text = "";
        try
        {
            var start = System.Diagnostics.Stopwatch.StartNew();
            var result = await item.Run();
            if (revision != _revision) return;
            if (!automatic)
            {
                Recent.Remove(item.Key);
                Recent.Insert(0, item.Key);
                if (Recent.Count > 12) Recent.RemoveAt(12);
            }
            _completed = DateTimeOffset.Now;
            ResultTime.Visibility = Visibility.Visible;
            ResultTime.Text = $"{DateTime.Now:HH:mm:ss} · 用时 {start.ElapsedMilliseconds} ms";
            if (Result.Text != result) Result.Text = result;
            if (Interval.Visibility == Visibility.Visible) DrawChart(Catalog.Window());
            if (_last != null)
            {
                Changes.Visibility = Visibility.Visible;
                Delta.Text = ToolComparison.Compare(_last, result, Catalog.UsesSamples(item),
                    KeepBaseline.IsChecked == true);
            }
            if (KeepBaseline.IsChecked != true) _last = result;
            KeepBaseline.IsEnabled = true;
        }
        catch (Exception ex)
        {
            if (revision != _revision) return;
            _completed = null;
            Live.IsOn = false;
            ResultTime.Visibility = Chart.Visibility = Changes.Visibility = Visibility.Collapsed;
            Result.Text = $"操作未完成，已停止自动更新。{ex.Message}";
        }
        finally
        {
            if (revision == _revision)
            {
                Run.IsEnabled = true;
                Batch.IsEnabled = ToolIndex.Batch(Library.Items.OfType<Tool>()).Length > 0;
                Cancel.Visibility = Running.Visibility = Visibility.Collapsed;
            }
        }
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

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (Result.Text.Length == 0) return;
        try
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            var stamp = _completed?.ToString("g") ?? "未完成";
            package.SetText($"{Heading.Text} · {stamp}\n{Result.Text}");
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            Hint.Text = "已复制结果";
        }
        catch { Hint.Text = "无法访问剪贴板"; }
    }

    private void Library_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter && Run.IsEnabled)
        {
            e.Handled = true;
            Run_Click(sender, e);
        }
    }

    private void Live_Toggled(object sender, RoutedEventArgs args)
    {
        if (Live.IsOn && Library.SelectedItem is Tool { CanRefresh: true }) _refresh.Start();
        else _refresh.Stop();
    }

    private async void Batch_Click(object sender, RoutedEventArgs args)
    {
        Live.IsOn = false;
        _showList = false;
        LayoutTools();
        Chart.Visibility = Changes.Visibility = ResultTime.Visibility = Visibility.Collapsed;
        _last = null;
        KeepBaseline.IsChecked = false;
        _completed = null;
        KeepBaseline.IsEnabled = false;
        var items = ToolIndex.Batch(Library.Items.OfType<Tool>());
        if (items.Length == 0) return;
        Run.IsEnabled = Batch.IsEnabled = false;
        Live.IsEnabled = false;
        Heading.Text = "批量检查";
        Result.Text = "";
        var revision = ++_revision;
        Cancel.Visibility = Running.Visibility = Visibility.Visible;
        try
        {
            var report = new List<string>();
            foreach (var tool in items)
            {
                if (revision != _revision) return;
                GroupBadge.Text = $"第 {report.Count + 1} / {items.Length} 项 · {tool.Name}";
                try { report.Add($"{tool.Key}\n{await tool.Run()}"); }
                catch (Exception ex) { report.Add($"{tool.Key}  ·  {ex.Message}"); }
                if (revision != _revision) return;
                Result.Text = string.Join("\n\n", report);
                await Task.Yield();
            }
            if (revision != _revision) return;
            _completed = DateTimeOffset.Now;
            Result.Text = report.Count == 0 ? "没有可批量检查的项目" : string.Join("\n\n", report);
            Heading.Text = "批量检查";
            GroupBadge.Text = $"{items.Length} 项只读检查";
            Scroller.ChangeView(null, 0, null, true);
        }
        finally
        {
            if (revision == _revision)
            {
                Batch.IsEnabled = true;
                Run.IsEnabled = Library.SelectedItem != null;
                Live.IsEnabled = Library.SelectedItem is Tool { CanRefresh: true };
                Cancel.Visibility = Running.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void Forget_Click(object sender, RoutedEventArgs e)
    {
        Recent.Clear();
        _lastKey = null;
        Catalog.ClearSnapshots();
        _refresh.Stop();
        Live.IsOn = false;
        Populate();
        Describe(reset: true);
        Hint.Text = "已清除本次工具结果、路由快照和最近运行。收藏保持不变。";
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _revision++;
        Live.IsOn = false;
        Cancel.Visibility = Running.Visibility = Visibility.Collapsed;
        Run.IsEnabled = Library.SelectedItem != null;
        Batch.IsEnabled = ToolIndex.Batch(Library.Items.OfType<Tool>()).Length > 0;
        Live.IsEnabled = Library.SelectedItem is Tool { CanRefresh: true };
        Result.Text = (Heading.Text == "批量检查" && Result.Text.Length != 0 ? Result.Text + "\n\n" : "")
            + "已停止等待。已发送的操作可能仍在完成。";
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

    private Reading[] _chartRows = [];

    private void DrawChart(Reading[] rows)
    {
        if (rows.Length < 2 || !App.History.Recording) { Chart.Visibility = Visibility.Collapsed; return; }
        var time = Stay.IsChecked == true && _chartRows.Length != 0 ?
            _chartRows[Math.Clamp((int)CursorPoint.Value, 0, _chartRows.Length - 1)].At : (DateTimeOffset?)null;
        _chartRows = rows;
        CursorPoint.Maximum = rows.Length - 1;
        CursorPoint.Value = time.HasValue ? Math.Max(0, Array.FindIndex(rows, r => r.At >= time.Value)) : rows.Length - 1;
        ShowPoint();
        Chart.Visibility = Visibility.Visible;
        var width = Math.Max(1, (Graph.ActualWidth > 0 ? Graph.ActualWidth : Heading.ActualWidth) - 16);
        var group = PlotType.SelectedIndex switch
        {
            1 => "信号分析", 2 => "续航分析", 3 => "佩戴节奏", 4 => "充电检查", _ => (Library.SelectedItem as Tool)?.Group
        };
        var gap = PlotType.SelectedIndex == 5;
        var power = gap || group == "续航分析";
        var wear = !gap && group == "佩戴节奏";
        var charge = !gap && group == "充电检查";
        var values = rows.Select(r => (double)(gap ? (r.Known ? r.Gap : -1) : charge ? r.Charge : wear ? r.Wear : power ? r.Weak : r.Signal)).ToArray();
        var valid = values.Where(v => !power || v >= 0).ToArray();
        if (valid.Length < 2)
        {
            Series.Points = new Microsoft.UI.Xaml.Media.PointCollection();
            Legend.Text = "已知电量不足，请选择其他指标。";
            return;
        }
        var low = wear || charge ? 0 : valid.Min();
        var high = wear || charge ? 3 : valid.Max();
        var points = new Microsoft.UI.Xaml.Media.PointCollection();
        int stride = Math.Max(1, values.Length / 400);
        for (int i = 0; i < values.Length; i += stride)
        {
            if (power && values[i] < 0) continue;
            var y = high == low ? 50 : 90 - 80 * (values[i] - low) / (high - low);
            points.Add(new Windows.Foundation.Point(8 + width * i / (values.Length - 1), y));
        }
        Series.Points = points;
        Legend.Text = gap ? $"左右差距 {low:0}–{high:0} 个百分点" : charge ? "充电状态 · 从低到高：未充 / 左 / 右 / 双耳" : wear ? "佩戴状态 · 从低到高：未佩戴 / 左 / 右 / 双耳" : power ? $"双耳较低电量 {low:0}–{high:0}% · 缺失点沿用原始时间位置，连线仅供参考" : $"信号   {low:0} 至 {high:0} dBm    ·    每秒采样，横轴按采样顺序";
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

    private void Cursor_Changed(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs args) => ShowPoint();
    private void ShowPoint()
    {
        if (_chartRows.Length == 0) return;
        var row = _chartRows[Math.Clamp((int)CursorPoint.Value, 0, _chartRows.Length - 1)];
        Crosshair.Margin = new Thickness(8 + Math.Max(0, Graph.ActualWidth - 16) * CursorPoint.Value / Math.Max(1, CursorPoint.Maximum), 0, 0, 0);
        PointLabel.Text = $"{row.At:HH:mm:ss}  ·  {row.Signal} dBm  ·  {row.Side}\n左 {row.Device.Left.Display}    右 {row.Device.Right.Display}    盒 {row.Device.Case.Display}";
    }

    private void Graph_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        var fraction = Math.Clamp((e.GetPosition(Graph).X - 8) / Math.Max(1, Graph.ActualWidth - 16), 0, 1);
        CursorPoint.Value = Math.Round(CursorPoint.Maximum * fraction);
    }

    private void PlotType_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (IsLoaded && _chartRows.Length > 1) DrawChart(_chartRows);
    }

    private void CopyPoint_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText(PointLabel.Text);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            Hint.Text = "已复制当前采样";
        }
        catch { Hint.Text = "无法访问剪贴板"; }
    }

    private void Weak_Click(object sender, RoutedEventArgs e)
    {
        if (_chartRows.Length > 0) CursorPoint.Value = Array.IndexOf(_chartRows, _chartRows.MinBy(x => x.Signal));
    }

    private void NextEdge_Click(object sender, RoutedEventArgs e)
    {
        for (int i = (int)CursorPoint.Value + 1; i < _chartRows.Length; i++)
        {
            var a = _chartRows[i-1].Device;
            var b = _chartRows[i].Device;
            if (a.Left == b.Left && a.Right == b.Right && a.Case == b.Case) continue;
            CursorPoint.Value = i;
            return;
        }
        CursorPoint.Value = 0;
        Hint.Text = "没有后续变化，已返回起点。";
    }
}
