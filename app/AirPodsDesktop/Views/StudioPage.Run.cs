using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StudioPage
{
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
            var window = new AnalysisWindow(App.History, Catalog.WindowSeconds);
            var result = await item.Run(window);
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
            if (item.UsesSamples) DrawChart(window.Rows);
            if (_last != null)
            {
                Changes.Visibility = Visibility.Visible;
                Delta.Text = ToolComparison.Compare(_last, result, item.UsesSamples,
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
                Batch.IsEnabled = Library.Items.OfType<Tool>().Any(t => t.CanRefresh);
                Cancel.Visibility = Running.Visibility = Visibility.Collapsed;
            }
        }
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
        if (!Batch.IsEnabled) return;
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
            var window = new AnalysisWindow(App.History, Catalog.WindowSeconds);
            var report = new List<string>();
            foreach (var tool in items)
            {
                if (revision != _revision || !Catalog.Available(tool.Key)) return;
                GroupBadge.Text = $"第 {report.Count + 1} / {items.Length} 项 · {tool.Name}";
                try { report.Add($"{tool.Key}\n{await tool.Run(window)}"); }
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
        Batch.IsEnabled = Library.Items.OfType<Tool>().Any(t => t.CanRefresh);
        Live.IsEnabled = Library.SelectedItem is Tool { CanRefresh: true };
        Result.Text = (Heading.Text == "批量检查" && Result.Text.Length != 0 ? Result.Text + "\n\n" : "")
            + "已停止等待。已发送的操作可能仍在完成。";
    }
}
