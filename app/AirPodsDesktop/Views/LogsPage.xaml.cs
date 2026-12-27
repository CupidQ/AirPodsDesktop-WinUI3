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
        _follow.Tick += async (_, _) =>
        {
            if (_isLoaded && Follow.IsChecked && DetailsBar.Visibility != Visibility.Visible &&
                _readGate.CurrentCount != 0) await RefreshAsync();
        };
        Loaded += async (_, _) =>
        {
            _isLoaded = true;
            int version = ++_refreshVersion;
            try
            {
                var files = await Task.Run(() => LogFileSet.Recent(LogDir, CancellationToken.None));
                if (!_isLoaded || version != _refreshVersion) return;
                while (LogFiles.Items.Count > 1) LogFiles.Items.RemoveAt(1);
                foreach (var file in files) LogFiles.Items.Add(file);
            }
            catch
            {
                if (_isLoaded && version == _refreshVersion) Counts.Text = "无法列出日志文件。";
            }
            if (!_isLoaded || version != _refreshVersion) return;
            if (LogFiles.SelectedIndex != 0) LogFiles.SelectedIndex = 0;
            else await RefreshAsync();
        };
        Unloaded += (_, _) =>
        {
            _isLoaded = false;
            _detailFilters = null;
            _follow.Stop();
            _previous = null;
            _entries = [];
            _readError = _source = null;
            LogText.Text = "";
            Follow.IsChecked = false;
            Mask.IsChecked = true;
            Query.Text = Exclude.Text = "";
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
            LogWindow window;
            try
            {
                window = await Task.Run(() => LogFileSet.Read(LogDir, file, token), token).ConfigureAwait(false);
            }
            finally { _readGate.Release(); }
            Publish(window, version);
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            Publish(new(null, [], "读取日志失败，请检查文件权限后重试。"), version);
        }
    }

    private void Publish(LogWindow window, int version)
    {
        _ = DispatcherQueue.TryEnqueue(() =>
        {
            // Old reads cannot overwrite a newer refresh or an unloaded page.
            if (_isLoaded && version == _refreshVersion)
            {
                _previous = window.Source != null && window.Source == _source ? _entries : null;
                _entries = window.Entries;
                _source = window.Source;
                _readError = window.Error;
                Render();
            }
        });
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(LogDir);
            var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(LogDir);
            if (_isLoaded && !await Windows.System.Launcher.LaunchFolderAsync(folder))
                Counts.Text = "系统未能打开日志目录。";
        }
        catch { if (_isLoaded) Counts.Text = "无法打开日志目录，请检查本地文件权限。"; }
    }

    private string? _source, _readError;
    private string[]? _previous;
    private string[] _entries = [];

    // WinUI may deliver TextChanged after Reset has rendered and a detail view
    // has opened. Only user input that differs from the captured filters can
    // leave the preview. Never let delayed events resurface raw log entries.
    private (string Query, string Exclude, int Level, int Topic)? _detailFilters;
    private (string, string, int, int) FiltersNow() =>
        (Query.Text, Exclude.Text, Severity.SelectedIndex, SourceFilter.SelectedIndex);

    private void FiltersChanged()
    {
        if (!_isLoaded || _detailFilters == FiltersNow()) return;
        Render();
    }

    private void Query_Changed(object sender, TextChangedEventArgs e) => FiltersChanged();

    private void ShowState()
    {
        Protect.Visibility = Mask.IsChecked ? Visibility.Collapsed : Visibility.Visible;
        ViewState.Text = (Mask.IsChecked ? "常见标识已遮盖" : "正在显示原始标识") +
            (Follow.IsChecked ? "  ·  每 5 秒更新" : "  ·  手动刷新");
        Filters.Header = SourceFilter.SelectedIndex > 0 || !string.IsNullOrWhiteSpace(Exclude.Text) ||
            LogFiles.SelectedIndex > 0 ? "日志文件与筛选  ·  已选择" : "日志文件与筛选";
    }

    private void Protect_Click(object sender, RoutedEventArgs e)
    {
        Mask.IsChecked = true;
        Render();
    }

    private void Render()
    {
        if (!_isLoaded) return;
        _detailFilters = null;
        ShowState();
        Compare.IsEnabled = _previous != null;
        CopyMasked.IsEnabled = false;
        DetailsBar.Visibility = Visibility.Collapsed;
        ConfirmCopy.Visibility = Visibility.Collapsed;
        if (_entries.Length == 0)
        {
            Protect.Visibility = Visibility.Collapsed;
            Counts.Text = _readError ?? "暂无可读日志";
            LogText.Text = _readError ?? "打开扫描或播放功能后，刷新查看运行记录。";
            return;
        }
        var rows = LogExplorer.SelectRows(_entries, Query.Text, Severity.SelectedIndex, Exclude.Text, SourceFilter.SelectedIndex);
        if (Newest.IsChecked) Array.Reverse(rows);
        var (warnings, errors) = LogExplorer.CountLevels(rows);
        Counts.Text = $"{_source}    匹配 {rows.Length} / {_entries.Length}    警告 {warnings}    错误 {errors}";
        if (GroupRepeats.IsChecked) rows = LogExplorer.Group(rows).ToArray();
        bool headers = HideDetails.IsChecked, mask = Mask.IsChecked;
        for (int i = 0; i < rows.Length; i++)
        {
            var text = rows[i];
            int end = headers ? text.IndexOf('\n') : -1;
            if (end >= 0)
                text = text[..text.AsSpan(0, end).TrimEnd().Length];
            if (mask) text = LogExplorer.Redact(text);
            rows[i] = text;
        }
        CopyMasked.IsEnabled = rows.Length > 0;
        LogText.FontSize = LargeType.IsChecked ? 17 : 12;
        LogText.LineHeight = LargeType.IsChecked ? 26 : 20;
        LogText.TextWrapping = NoWrap.IsChecked ? TextWrapping.NoWrap : TextWrapping.Wrap;
        Reader.HorizontalScrollMode = NoWrap.IsChecked ? ScrollMode.Enabled : ScrollMode.Disabled;
        Reader.HorizontalScrollBarVisibility = NoWrap.IsChecked ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        LogText.Text = rows.Length == 0 ? "没有匹配的记录" : string.Join(Environment.NewLine, rows);
        int version = _refreshVersion;
        if (Pinned.IsChecked) DispatcherQueue.TryEnqueue(() =>
        {
            if (_isLoaded && version == _refreshVersion && Pinned.IsChecked)
                Reader.ChangeView(null, Newest.IsChecked ? 0 : Reader.ScrollableHeight, null, true);
        });
    }

    private void Filters_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 410;
        Grid.SetColumnSpan(Query, narrow ? 2 : 1);
        Grid.SetRow(Severity, narrow ? 1 : 0);
        Grid.SetColumn(Severity, narrow ? 0 : 1);
        Grid.SetColumnSpan(Severity, narrow ? 2 : 1);
    }

    private void Severity_Changed(object sender, SelectionChangedEventArgs e) => FiltersChanged();

    private async void LogFiles_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_isLoaded) return;
        _detailFilters = null;
        _previous = null;
        _entries = [];
        _source = null;
        LogText.Text = "";
        DetailsBar.Visibility = ConfirmCopy.Visibility = Visibility.Collapsed;
        CopyMasked.IsEnabled = Compare.IsEnabled = false;
        Counts.Text = "正在读取日志…";
        await RefreshAsync();
    }

    private void Follow_Click(object sender, RoutedEventArgs e)
    {
        if (Follow.IsChecked) { Render(); _follow.Start(); _ = RefreshAsync(); }
        else _follow.Stop();
        ShowState();
    }

    private void Options_Click(object sender, RoutedEventArgs e) => Render();

    private void Report_Click(object sender, RoutedEventArgs e)
        => PreviewCopy(EnvironmentText() + "\n" + LogExplorer.Totals(_entries),
            "诊断摘要", "仅含环境和本次尾读统计，不含日志正文。");

    private void CopyMasked_Click(object sender, RoutedEventArgs e)
    {
        PreviewCopy(LogExplorer.Redact(LogText.Text), "遮盖预览", "可能仍含个人信息。请检查下方全文。");
    }

    private void PreviewCopy(string body, string title, string hint)
    {
        if (string.IsNullOrWhiteSpace(body)) return;
        PauseForDetails();
        Protect.Visibility = Visibility.Collapsed;
        ViewState.Text = "分享预览  ·  已暂停刷新";
        Counts.Text = title;
        DetailsHint.Text = hint;
        ConfirmCopy.Visibility = Visibility.Visible;
        LogText.Text = body;
        BackToLogs.Focus(FocusState.Programmatic);
    }

    private void ConfirmCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!_isLoaded || DetailsBar.Visibility != Visibility.Visible || ConfirmCopy.Visibility != Visibility.Visible) return;
        DetailsHint.Text = PrivateClipboard.Copy(LogExplorer.Redact(LogText.Text))
            ? "已复制，已请求禁用历史与漫游。" : "无法访问剪贴板，请重试。";
    }

    private void Jump_Click(object sender, RoutedEventArgs e)
        => Reader.ChangeView(null, Newest.IsChecked ? 0 : Reader.ScrollableHeight, null);

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        Query.Text = Exclude.Text = "";
        Severity.SelectedIndex = SourceFilter.SelectedIndex = 0;
        GroupRepeats.IsChecked = HideDetails.IsChecked = false;
        Render();
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        Render();
        Query.Focus(FocusState.Programmatic);
    }

    private void PauseForDetails()
    {
        _detailFilters = FiltersNow();
        DetailsBar.Visibility = Visibility.Visible;
        ConfirmCopy.Visibility = Visibility.Collapsed;
        DetailsHint.Text = "已暂停自动刷新。";
        Reader.ChangeView(null, 0, null, true);
        MotionFx.Arrive(DetailsBar, y: -4);
        ++_refreshVersion;
        CancelRefresh();
        _follow.Stop();
        Follow.IsChecked = false;
        ShowState();
    }

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
        PauseForDetails();
        ViewState.Text = "增量对比  ·  常见标识已遮盖";
        Protect.Visibility = Visibility.Collapsed;
        var delta = _previous == null ? null : LogExplorer.Added(_previous, _entries);
        CopyMasked.IsEnabled = delta?.Length > 0;
        Counts.Text = delta == null ? "两次记录没有连续片段" : $"本次尾读新增 {delta.Length} 条可识别记录";
        LogText.Text = delta == null ? "日志可能已滚动或更换。刷新后再试。" :
            delta.Length == 0 ? "没有新记录" : LogExplorer.Redact(string.Join(Environment.NewLine, delta));
    }

    private void Environment_Click(object sender, RoutedEventArgs e)
    {
        PauseForDetails();
        CopyMasked.IsEnabled = true;
        ViewState.Text = "本机信息  ·  自动刷新已暂停";
        Protect.Visibility = Visibility.Collapsed;
        Counts.Text = "运行环境";
        LogText.Text = EnvironmentText();
    }

    private static string EnvironmentText()
    {
        return $"应用 {typeof(App).Assembly.GetName().Version}  ·  核心 {App.Core.CoreVersion}\n" +
            $"Windows {Environment.OSVersion.Version}  ·  .NET {Environment.Version}\n" +
            $"进程 {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}\n" +
            $"扫描 {(App.Core.IsScannerRunning ? "运行中" : "已暂停")}  ·  信号下限 {App.Core.GetRadioSettings().RssiMin} dBm";
    }

    private void Advice_Click(object sender, RoutedEventArgs e)
    {
        PauseForDetails();
        var hints = new List<string>();
        if (!App.Core.IsScannerRunning) hints.Add("扫描已暂停。请先打开系统蓝牙，再开始扫描。");
        if (App.Core.GetRadioSettings().BoundDeviceAddress != 0) hints.Add("已锁定广播地址。若设备已换址，请解除锁定。");
        if (_entries.Any(x => LogExplorer.Level(x) > 0 && x.Contains("playback", StringComparison.OrdinalIgnoreCase)))
            hints.Add("播放器报告异常。请确认系统媒体面板能控制该应用。");
        if (_entries.Any(x => x.Contains("Low battery", StringComparison.OrdinalIgnoreCase))) hints.Add("日志含低电量提醒。请在设备页核对最新电量。");
        CopyMasked.IsEnabled = true;
        ViewState.Text = "本机检查  ·  自动刷新已暂停";
        Protect.Visibility = Visibility.Collapsed;
        Counts.Text = "排查建议";
        LogText.Text = hints.Count == 0 ? "当前日志未匹配到已知情况，可切到警告以上检查异常。" : string.Join(Environment.NewLine, hints);
    }
}
