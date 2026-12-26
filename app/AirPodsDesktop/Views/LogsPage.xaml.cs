using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class LogsPage : Page
{
    private readonly SemaphoreSlim _readGate = new(1, 1);
    private CancellationTokenSource? _refreshCancellation;
    private int _refreshVersion;
    private bool _isLoaded;

    private static string LogDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AirPodsDesktop", "logs");

    private readonly DispatcherTimer _follow = new() { Interval = TimeSpan.FromSeconds(5) };

    public LogsPage()
    {
        InitializeComponent();
        _follow.Tick += async (_, _) => { if (_readGate.CurrentCount != 0) await RefreshAsync(); };
        Loaded += async (_, _) =>
        {
            _isLoaded = true;
            try
            {
                var files = await Task.Run(() => Directory.Exists(LogDir)
                    ? Directory.EnumerateFiles(LogDir, "apd-*.log").OrderByDescending(File.GetLastWriteTimeUtc)
                        .Take(31).Select(Path.GetFileName).ToArray() : []);
                if (!_isLoaded) return;
                foreach (var file in files) LogFiles.Items.Add(file);
            }
            catch (Exception ex) { Counts.Text = ex.Message; }
            LogFiles.SelectedIndex = 0;
            await RefreshAsync();
        };
        Unloaded += (_, _) =>
        {
            _isLoaded = false;
            _follow.Stop();
            ++_refreshVersion;
            CancelRefresh();
        };
    }

    private void CancelRefresh()
    {
        _refreshCancellation?.Cancel();
        _refreshCancellation?.Dispose();
        _refreshCancellation = null;
    }

    private async Task RefreshAsync()
    {
        var file = LogFiles.SelectedItem as string;
        var version = ++_refreshVersion;
        CancelRefresh();
        _refreshCancellation = new CancellationTokenSource();
        var token = _refreshCancellation.Token;
        try
        {
            await _readGate.WaitAsync(token).ConfigureAwait(false);
            string text;
            try
            {
                text = await Task.Run(() => ReadLatestLog(token, file), token).ConfigureAwait(false);
            }
            finally { _readGate.Release(); }
            Publish(text, version);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Publish($"读取日志失败: {ex.Message}", version);
        }
    }

    private void Publish(string text, int version)
    {
        _ = DispatcherQueue.TryEnqueue(() =>
        {
            // Old reads cannot overwrite a newer refresh or an unloaded page.
            if (_isLoaded && version == _refreshVersion)
            {
                _previous = _entries;
                _entries = LogExplorer.Parse(text);
                Render();
            }
        });
    }

    private static string ReadLatestLog(CancellationToken token, string? selected)
    {
        token.ThrowIfCancellationRequested();
        if (!Directory.Exists(LogDir)) return "（暂无日志）";
        if (selected != null) return Native.ReadLogTail(Path.Combine(LogDir, Path.GetFileName(selected)));
        string? latest = null;
        var latestTime = DateTime.MinValue;
        foreach (var file in Directory.EnumerateFiles(LogDir, "apd-*.log"))
        {
            token.ThrowIfCancellationRequested();
            var time = File.GetLastWriteTimeUtc(file);
            if (latest is null || time > latestTime) { latest = file; latestTime = time; }
        }
        if (latest is null) return "（暂无日志）";
        token.ThrowIfCancellationRequested();
        var text = Native.ReadLogTail(latest);
        token.ThrowIfCancellationRequested();
        return text;
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(LogDir);
        await Windows.System.Launcher.LaunchFolderAsync(
            await Windows.Storage.StorageFolder.GetFolderFromPathAsync(LogDir));
    }

    private string[] _previous = [];
    private string[] _entries = [];
    private void Query_Changed(object sender, TextChangedEventArgs e) => Render();

    private void Render()
    {
        if (!_isLoaded) return;
        var rows = LogExplorer.Filter(_entries, Query.Text, Severity.SelectedIndex).ToArray();
        if (!string.IsNullOrWhiteSpace(Exclude.Text))
            rows = rows.Where(x => !x.Contains(Exclude.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        string[] terms = SourceFilter.SelectedIndex switch
        {
            1 => ["scan", "bluetooth", "watcher", "扫描", "蓝牙"], 2 => ["media", "playback", "SMTC", "播放"],
            3 => ["battery", "lid", "电量"], _ => []
        };
        if (terms.Length != 0) rows = rows.Where(x => terms.Any(t => x.Contains(t, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (Newest.IsChecked) Array.Reverse(rows);
        Counts.Text = $"匹配 {rows.Length} / {_entries.Length}    警告 {rows.Count(x => LogExplorer.Level(x) == 1)}    错误 {rows.Count(x => LogExplorer.Level(x) == 2)}";
        if (GroupRepeats.IsChecked) rows = LogExplorer.Group(rows).ToArray();
        if (HideDetails.IsChecked) rows = rows.Select(line => line.Split('\n', 2)[0].TrimEnd()).ToArray();
        if (Mask.IsChecked) rows = rows.Select(LogExplorer.Redact).ToArray();
        LogText.FontSize = LargeType.IsChecked ? 17 : 12;
        LogText.LineHeight = LargeType.IsChecked ? 26 : 20;
        LogText.TextWrapping = NoWrap.IsChecked ? TextWrapping.NoWrap : TextWrapping.Wrap;
        Reader.HorizontalScrollMode = NoWrap.IsChecked ? ScrollMode.Enabled : ScrollMode.Disabled;
        Reader.HorizontalScrollBarVisibility = NoWrap.IsChecked ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        LogText.Text = rows.Length == 0 ? "没有匹配的记录" : string.Join(Environment.NewLine, rows);
        if (Pinned.IsChecked) DispatcherQueue.TryEnqueue(() =>
            Reader.ChangeView(null, Newest.IsChecked ? 0 : Reader.ScrollableHeight, null, true));
    }

    private void Severity_Changed(object sender, SelectionChangedEventArgs e) => Render();

    private async void LogFiles_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoaded) await RefreshAsync();
    }

    private void Follow_Click(object sender, RoutedEventArgs e)
    {
        if (Follow.IsChecked) _follow.Start();
        else _follow.Stop();
    }

    private void Options_Click(object sender, RoutedEventArgs e) => Render();

    private void CopyMasked_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(LogExplorer.Redact(LogText.Text));
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            Counts.Text = "已复制，分享前请复查其他敏感信息。";
        }
        catch { Counts.Text = "无法访问剪贴板"; }
    }

    private void Jump_Click(object sender, RoutedEventArgs e)
        => Reader.ChangeView(null, Reader.ScrollableHeight, null);

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        Query.Text = Exclude.Text = "";
        Severity.SelectedIndex = SourceFilter.SelectedIndex = 0;
        GroupRepeats.IsChecked = HideDetails.IsChecked = false;
        Render();
    }

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        _follow.Stop();
        Follow.IsChecked = false;
        var delta = _entries.Except(_previous).ToArray();
        Counts.Text = $"上次读取后出现 {delta.Length} 条不同记录";
        LogText.Text = LogExplorer.Redact(string.Join(Environment.NewLine, delta));
    }

    private void Environment_Click(object sender, RoutedEventArgs e)
    {
        _follow.Stop();
        Follow.IsChecked = false;
        Counts.Text = "运行环境 · 刷新返回日志";
        LogText.Text = $"应用 {typeof(App).Assembly.GetName().Version}  ·  核心 {App.Core.CoreVersion}\n" +
            $"Windows {Environment.OSVersion.Version}  ·  .NET {Environment.Version}\n" +
            $"进程 {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}\n" +
            $"扫描 {(App.Core.IsScannerRunning ? "运行中" : "已暂停")}  ·  信号下限 {App.Core.GetSettings().RssiMin} dBm";
    }

    private void Advice_Click(object sender, RoutedEventArgs e)
    {
        _follow.Stop();
        Follow.IsChecked = false;
        var hints = new List<string>();
        if (!App.Core.IsScannerRunning) hints.Add("扫描已暂停。请先打开系统蓝牙，再开始扫描。");
        if (App.Core.GetSettings().BoundDeviceAddress != 0) hints.Add("已锁定广播地址。若设备已换址，请解除锁定。");
        if (_entries.Any(x => LogExplorer.Level(x) > 0 && x.Contains("playback", StringComparison.OrdinalIgnoreCase)))
            hints.Add("播放器报告异常。请确认系统媒体面板能控制该应用。");
        if (_entries.Any(x => x.Contains("Low battery", StringComparison.OrdinalIgnoreCase))) hints.Add("日志含低电量提醒。请在设备页核对最新电量。");
        Counts.Text = "排查建议 · 刷新返回日志";
        LogText.Text = hints.Count == 0 ? "当前日志未匹配到已知情况，可切到警告以上检查异常。" : string.Join(Environment.NewLine, hints);
    }
}
