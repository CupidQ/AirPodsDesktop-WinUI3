using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private sealed record Choice(Session Source, string Name)
    {
        public override string ToString() => Name;
    }

    private Session? _subscribed;
    private Session? Current { get; set; }
    private bool _updatingSources;
    private void Player_Loaded(object sender, RoutedEventArgs args)
    {
        MotionFx.AvailabilityChanged += UpdateArtEffects;
        UpdateArtEffects();
#if !APD_PAGE_PROBE
        _ = RefreshAsync();
#endif
    }

    private int _refreshId;

    private async Task RefreshAsync()
    {
        if (!Studio.Catalog.Enabled("player")) { Message.Text = "播放器组件已停用"; return; }
        int revision = ++_refreshId;
        try
        {
            var manager = _manager ?? await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (!IsLoaded || revision != _refreshId) return;
            if (_manager == null)
            {
                manager.SessionsChanged += SessionsChanged;
                try { manager.CurrentSessionChanged += CurrentSessionChanged; }
                catch
                {
                    manager.SessionsChanged -= SessionsChanged;
                    throw;
                }
                _manager = manager;
            }
            var active = _sourceList.Reconcile(PlatformView.Snapshot(manager.GetSessions()));
            foreach (var entry in _descriptions.Keys.ToArray())
                if (!active.Any(s => ReferenceEquals(s, entry))) _descriptions.Remove(entry);
            var choices = active.Select(DescribeSession).ToArray();
            _systemSource = manager.GetCurrentSession();
            var old = _sourceList.Select(Current, _systemSource, FollowSystem.IsChecked);
            ShowScope(old);
            Sources.IsEnabled = choices.Length > 0;
            bool waiting = old == null && choices.Length != 0;
            Sources.PlaceholderText = choices.Length == 0 ? "暂无播放器" : "选择播放器";
            EmptyTitle.Text = waiting ? "等待系统选择播放器" : "还没有播放内容";
            EmptyGuide.Text = waiting ? "上方还有可用音源。手动选择一个播放器，或回到应用中开始播放。" :
                "在音乐应用或浏览器里播放一首歌或一段视频。支持 Windows 媒体控制的应用会自动出现在这里。";
            if (SameChoices(choices) && ReferenceEquals(Current, old)) return;
            _updatingSources = true;
            try
            {
                Sources.ItemsSource = choices;
                Sources.SelectedItem = choices.FirstOrDefault(c => ReferenceEquals(c.Source, old));
            }
            finally { _updatingSources = false; }
            bool closed = Current != null && !ReferenceEquals(Current, old) && !FollowSystem.IsChecked;
            ActivateSource(old);
            if (closed) Message.Text = old == null ? "所选播放器已关闭" :
                $"原播放器已关闭，现已切换到 {DescribeSession(old).Name}";
        }
        catch
        {
            if (revision != _refreshId) return;
            ReleaseManager();
            Message.Text = "暂时无法获取系统播放器。请检查应用是否仍在运行，再刷新。";
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (!RefreshSource.IsEnabled) return;
        RefreshSource.IsEnabled = false;
        try
        {
            Message.Text = "";
            await RefreshAsync();
            if (!IsLoaded || !string.IsNullOrEmpty(Message.Text)) return;
            if (Current != null)
            {
                Tick();
                UpdateActions();
            }
            if (string.IsNullOrEmpty(Message.Text)) Message.Text = Sources.Items.Count == 0 ?
                "暂时没有找到可用的播放器" : $"已更新 {Sources.Items.Count} 个音源";
        }
        finally { RefreshSource.IsEnabled = true; }
    }
    private void Source_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingSources || Sources.SelectedItem is not Choice selected) return;
        if (!ReferenceEquals(Current, selected.Source)) FollowSystem.IsChecked = false;
        ShowScope(selected.Source);
        ActivateSource(selected.Source);
    }

    private void ActivateSource(Session? selected)
    {
        if (ReferenceEquals(Current, selected)) return;
        EndTemporaryReveal();
        if (!App.Media.CanReveal) _private = true;
        Current = selected;
        SetCopyable();
        _commandId++;
        _busy = false;
        ToolTipService.SetToolTip(Sources, selected == null ? null : DescribeSession(selected).Name);
        _revision++;
        Message.Text = "";
        _playing = null;
        if (TrackName.MaxLines == 0) Details_Click(this, new RoutedEventArgs());
        PresentSource(Current != null);
        if (Current != null && !App.Options.StaticCover) MotionFx.Arrive(Jacket, y: 8);
        if (Current != null) MotionFx.Arrive(ActiveSource, 40, y: 6);
        TrackName.Text = _private ? "曲目信息已隐藏" : (Sources.SelectedItem as Choice)?.Name ?? "暂无播放";
        ClearArt();
        Artist.Text = "";
        Remaining.Text = "";
        _seeking = false;
        ResetMarks();
        Tick();
        Subscribe(Current);
        if (Current is { } s) _ = MetadataAsync(s, _revision);
        UpdateActions();
    }

    private void CurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
        => QueueRefresh(sender);

    private int _refreshPending;
    private void SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
        => QueueRefresh(sender);

    private void QueueRefresh(GlobalSystemMediaTransportControlsSessionManager sender)
    {
        if (Interlocked.Exchange(ref _refreshPending, 1) != 0) return;
        if (!DispatcherQueue.TryEnqueue(async () =>
        {
            Interlocked.Exchange(ref _refreshPending, 0);
            if (IsLoaded && ReferenceEquals(_manager, sender)) await RefreshAsync();
        })) Interlocked.Exchange(ref _refreshPending, 0);
    }

    private void UseCurrent_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var current = _manager?.GetCurrentSession();
            var match = Sources.Items.OfType<Choice>().FirstOrDefault(x => ReferenceEquals(x.Source, current));
            if (match != null)
            {
                Sources.SelectedItem = match;
                ToolTipService.SetToolTip(Sources, match.Name);
            }
            else Message.Text = "系统当前没有可匹配的会话";
        }
        catch { Message.Text = "无法读取系统当前会话"; }
    }


    private readonly MediaSources<Session> _sourceList = new();

    private readonly Dictionary<Session, Choice> _descriptions = new(ReferenceEqualityComparer.Instance);

    private Choice DescribeSession(Session session)
    {
        if (_descriptions.TryGetValue(session, out var known)) return known;
        string? id = null, title = null;
        try
        {
            id = session.SourceAppUserModelId;
            // 1809/1909 use Readable's package-name fallback, just like unpackaged players.
            if (id.Contains('!') && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
                title = Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(id)?.DisplayInfo?.DisplayName;
        }
        catch { /* Unpackaged players and sessions that just ended may have no app info. */ }
        return _descriptions[session] = new(session, _sourceList.Label(session, MediaSources<Session>.Readable(title, id)));
    }

    private bool SameChoices(Choice[] choices)
    {
        if (Sources.ItemsSource is not Choice[] previous || previous.Length != choices.Length) return false;
        for (var i = 0; i < choices.Length; i++)
            if (!ReferenceEquals(choices[i].Source, previous[i].Source) || choices[i].Name != previous[i].Name) return false;
        return true;
    }

    private async void FollowSystem_Click(object sender, RoutedEventArgs args)
    {
        await RefreshAsync();
    }

    private Session? _systemSource;

    private void ShowScope(Session? selected)
    {
        bool different = selected != null && !ReferenceEquals(selected, _systemSource);
        SourceScope.Text = FollowSystem.IsChecked ? "本页跟随系统当前播放器。手动切换后停止跟随。" :
            different ? "本页控制选中的应用。底栏和入耳联动仍控制系统当前播放器。" : "";
        SourceScope.Visibility = SourceScope.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Player_Unloaded(object sender, RoutedEventArgs args)
    {
        MotionFx.AvailabilityChanged -= UpdateArtEffects;
        _clock.Stop();
        _revision++;
        _refreshId++;
        Subscribe(null);
        Current = _systemSource = null;
        TrackName.Text = Artist.Text = Chapter.Text = "";
        Message.Text = "";
        ToolTipService.SetToolTip(Sources, null);
        SetCopyable();
        _commandId++;
        _busy = false;
        ClearArt();
        ReleaseManager();
        _sourceList.Reconcile([]);
        _descriptions.Clear();
        Sources.ItemsSource = null;
        FollowSystem.IsChecked = false;
        ResetMarks();
    }

    private void ReleaseManager()
    {
        if (_manager != null)
        {
            try { _manager.SessionsChanged -= SessionsChanged; }
            catch { /* The media broker may have exited. */ }
            try { _manager.CurrentSessionChanged -= CurrentSessionChanged; }
            catch { /* No source remains to watch. */ }
            _manager = null;
        }
    }
}
