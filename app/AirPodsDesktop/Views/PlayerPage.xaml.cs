using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Capabilities = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackControls;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage : Page
{
    private int _revision;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private const string PendingCommand = "正在等待播放器响应…";
    private int _commandId;
    private bool _busy;
    private bool? _playing;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;

    public PlayerPage()
    {
        InitializeComponent();
        PresentSource(false);
        Artist.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
            Artist.Visibility = string.IsNullOrWhiteSpace(Artist.Text) ? Visibility.Collapsed : Visibility.Visible);
        Artist.Visibility = Visibility.Collapsed;
        Message.RegisterPropertyChangedCallback(TextBlock.TextProperty, (_, _) =>
            Message.Visibility = string.IsNullOrWhiteSpace(Message.Text) ? Visibility.Collapsed : Visibility.Visible);
        _private = App.Options.ConcealTracks;
        Privacy.Content = _private ? "显示曲目信息" : "隐藏曲目信息";
        Privacy.IsEnabled = Studio.Catalog.Enabled("mediaInfo");
        Privacy.Visibility = Privacy.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        Sleeve.Shadow = new Microsoft.UI.Xaml.Media.ThemeShadow();
        Sleeve.Translation = new System.Numerics.Vector3(0, 0, 18);
        Position.ValueChanged += (_, _) =>
        {
            if (_autoPosition || _length <= TimeSpan.Zero) return;
            _seeking = true;
            PreviewClock();
        };
        Rate.ItemsSource = new[] { "0.5×", "0.75×", "1×", "1.25×", "1.5×", "1.75×", "2×" };
        ApplyBookmarkPrivacy();
        _clock.Tick += (_, _) => Tick();
        Loaded += Player_Loaded;
        Unloaded += Player_Unloaded;
    }

    private void UpdateActions()
    {
        GlobalSystemMediaTransportControlsSessionPlaybackInfo? info = null;
        try { info = Current?.GetPlaybackInfo(); }
        catch { Message.Text = "会话已关闭，请刷新。"; }
        Working.IsIndeterminate = _busy && MotionFx.Enabled;
        Working.Visibility = _busy ? Visibility.Visible : Visibility.Collapsed;
        if (_busy) Message.Text = PendingCommand;
        else if (Message.Text == PendingCommand) Message.Text = "";
        var controls = _busy ? null : info?.Controls;
        var playing = info?.PlaybackStatus == Status.Playing;
        PlaybackState.Text = info?.PlaybackStatus switch
        {
            Status.Playing => "正在播放", Status.Paused => "已暂停", Status.Changing => "正在切换",
            Status.Stopped => "播放已停止", Status.Opened => "等待播放", _ => "没有活动会话"
        };
        if (_playing != playing && info != null)
        {
            if (_playing.HasValue && !App.Options.StaticCover) MotionFx.Pop(Jacket, playing ? 1.038f : .965f);
            MotionFx.Pop(PlayGlyph, 1.16f);
            _playing = playing;
        }
        PlayGlyph.Glyph = playing ? "\uE769" : "\uE768";
        var label = playing ? "暂停" : "播放";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(PlayButton, label);
        ToolTipService.SetToolTip(PlayButton, label);
        PlayButton.IsEnabled = controls != null && MediaCommandGate.ResolveToggle(playing, controls.IsPlayEnabled,
            controls.IsPauseEnabled, controls.IsPlayPauseToggleEnabled).HasValue;
        Prev.IsEnabled = controls?.IsPreviousEnabled == true;
        Next.IsEnabled = controls?.IsNextEnabled == true;
        SyncSeeking(_timeline.Seekable && controls?.IsPlaybackPositionEnabled == true);
        Rate.IsEnabled = controls?.IsPlaybackRateEnabled == true;
        Rate.Header = $"播放速度 · 当前 {info?.PlaybackRate ?? 1:0.##}×";
        Shuffle.Content = info?.IsShuffleActive == true ? "关闭随机播放" : "开启随机播放";
        Shuffle.IsEnabled = controls?.IsShuffleEnabled == true;
        Loop.IsEnabled = controls?.IsRepeatEnabled == true;
        Loop.Header = info?.AutoRepeatMode switch
        {
            Windows.Media.MediaPlaybackAutoRepeatMode.Track => "循环 · 单曲",
            Windows.Media.MediaPlaybackAutoRepeatMode.List => "循环 · 列表",
            Windows.Media.MediaPlaybackAutoRepeatMode.None => "循环 · 关闭",
            _ => "循环 · 未提供"
        };
        Restart.IsEnabled = controls?.IsPlaybackPositionEnabled == true;
        StopButton.IsEnabled = controls?.IsStopEnabled == true;
        if (!_busy) Support.Text = controls == null ? "当前没有可用控制" :
            "播放器允许：" + string.Join(" · ", new[]
            {
                (controls.IsPlayEnabled,"播放"),(controls.IsPauseEnabled,"暂停"),(controls.IsNextEnabled,"下一首"),
                (controls.IsPlayPauseToggleEnabled && !controls.IsPlayEnabled && !controls.IsPauseEnabled,"播放或暂停"),
                (controls.IsPreviousEnabled,"上一首"),(controls.IsRepeatEnabled,"循环"),(controls.IsShuffleEnabled,"随机"),
                (controls.IsPlaybackRateEnabled,"倍速"),(controls.IsPlaybackPositionEnabled,"进度")
            }.Where(x=>x.Item1).Select(x=>x.Item2));
        if (!_busy)
        {
            foreach (var button in new Control[] { Rate, Loop, Restart, StopButton, Seek, Shuffle, Prev, Next })
                button.Visibility = Simple.IsOn && !button.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
        }
        // Capabilities
    }

    private async Task Command(Func<Session,Task<bool>> send)
    {
        if (_busy || Current is not { } session) return;
        var revision = _revision;
        _busy = true;
        int id = ++_commandId;
        UpdateActions();
        try
        {
            var result = await App.Playback.SendSelectedAsync(session, () => send(session));
            if (revision == _revision)
            {
                Message.Text = result == MediaResult.Accepted ? "播放器已接受操作" : MediaCommandGate.Describe(result);
                if (result == MediaResult.Accepted) MotionFx.Fade(Message);
                else MotionFx.Arrive(Message, y: 0, x: -7);
            }
        }
        finally
        {
            if (id == _commandId)
            {
                _busy = false;
                if (IsLoaded) UpdateActions();
            }
        }
    }

    private async void Play_Click(object sender, RoutedEventArgs e) =>
        await Command(PlaybackService.ToggleAsync);

    private async Task MetadataAsync(Session session, int revision)
    {
        if (_private || !Studio.Catalog.Enabled("mediaInfo")) return;
        try
        {
            var details = await session.TryGetMediaPropertiesAsync();
            if (_private) return;
            if (revision != _revision || details == null) return;
            if (!string.IsNullOrWhiteSpace(details.Title)) TrackName.Text = details.Title;
            MotionFx.Arrive(TrackName, y: 6);
            MotionFx.Arrive(Artist, 48, y: 5);
            Artist.Text = string.Join("  ·  ", new[] { details.Artist, details.AlbumTitle }.Where(x=>!string.IsNullOrWhiteSpace(x)));
            if (App.Options.NoCovers || details.Thumbnail == null) { LastCover.Source = Cover.Source = null; return; }
            using var stream = await details.Thumbnail.OpenReadAsync();
            if (revision != _revision || stream.Size > 12 * 1024 * 1024) return;
            var cover = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage { DecodePixelWidth = 388 };
            await cover.SetSourceAsync(stream);
            if (revision == _revision && !_private)
            {
                Cover.Source = cover;
                if (!App.Options.StaticCover && MotionFx.Enabled && App.Options.FadeLevel != 2)
                {
                    MotionFx.Fade(Cover, 0);
                    await Task.Delay(330);
                }
                if (revision == _revision) LastCover.Source = null;
            }
        }
        catch { if (revision == _revision) Message.Text = "当前播放器未提供媒体信息"; }
        finally { if (revision == _revision) LastCover.Source = null; }
    }

    private void Subscribe(Session? target)
    {
        try
        {
            if (_subscribed is { } old)
            {
                old.MediaPropertiesChanged -= MediaChanged;
                old.PlaybackInfoChanged -= StatusChanged;
            }
        }
        catch { /* the playback process has exited */ }
        _subscribed = target;
        if (target == null) return;
        try
        {
            target.MediaPropertiesChanged += MediaChanged;
            target.PlaybackInfoChanged += StatusChanged;
        }
        catch { Message.Text = "无法监听更新，可以手动刷新。"; }
    }

    private void MediaChanged(Session s, MediaPropertiesChangedEventArgs args) =>
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!IsLoaded || !ReferenceEquals(Current, s)) return;
            _seeking = false;
            ResetMarks();
            ClearProgress("正在读取进度");
            TrackName.Text = (Sources.SelectedItem as Choice)?.Name ?? "播放器";
            Artist.Text = "";
            LastCover.Source = !App.Options.StaticCover && MotionFx.Enabled && !_private ? Cover.Source : null;
            Cover.Source = null;
            _ = MetadataAsync(s, ++_revision);
        });

    private void StatusChanged(Session s, PlaybackInfoChangedEventArgs args) =>
        DispatcherQueue.TryEnqueue(() => { if (IsLoaded && ReferenceEquals(Current,s)) UpdateActions(); });

    private async void Prev_Click(object sender, RoutedEventArgs e) => await Command(async s => await s.TrySkipPreviousAsync());
    private async void Next_Click(object sender, RoutedEventArgs e) => await Command(async s => await s.TrySkipNextAsync());

    private async void Rate_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Rate.SelectedIndex < 0) return;
        double rate = 0.5 + Rate.SelectedIndex * 0.25;
        Rate.SelectedIndex = -1;
        await Command(async s => await s.TryChangePlaybackRateAsync(rate));
    }

    private async void Shuffle_Click(object sender, RoutedEventArgs e) =>
        await Command(async s => await s.TryChangeShuffleActiveAsync(s.GetPlaybackInfo().IsShuffleActive != true));

    private async void Loop_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Loop.SelectedIndex < 0) return;
        var mode = Loop.SelectedIndex switch
        {
            1 => Windows.Media.MediaPlaybackAutoRepeatMode.Track, 2 => Windows.Media.MediaPlaybackAutoRepeatMode.List,
            _ => Windows.Media.MediaPlaybackAutoRepeatMode.None
        };
        Loop.SelectedIndex = -1;
        await Command(async s => await s.TryChangeAutoRepeatModeAsync(mode));
    }

    private async void Restart_Click(object sender, RoutedEventArgs e) =>
        await GoToAsync(TimeSpan.Zero);

    private async void StopButton_Click(object sender, RoutedEventArgs e) =>
        await Command(async s => await s.TryStopAsync());

    private void CopyMetadata_Click(object sender, RoutedEventArgs e)
    {
        if (Current == null || _private || !Studio.Catalog.Enabled("mediaInfo")) { Message.Text = "没有可复制的媒体信息"; return; }
        try
        {
            var data = new Windows.ApplicationModel.DataTransfer.DataPackage();
            data.SetText($"{TrackName.Text}  ·  {Artist.Text}");
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(data);
            Message.Text = "已复制标题和艺人";
        }
        catch { Message.Text = "剪贴板不可用"; }
    }

    private bool _private;
    private void Privacy_Click(object sender, RoutedEventArgs e)
    {
        _private = !_private;
        RefreshChapter();
        DrawTicks();
        ApplyBookmarkPrivacy();
        _revision++;
        Privacy.Content = _private ? "显示曲目信息" : "隐藏曲目信息";
        LastCover.Source = Cover.Source = null;
        Artist.Text = "";
        TrackName.Text = (Sources.SelectedItem as Choice)?.Name ?? "暂无播放";
        if (!_private && Current is { } s) _ = MetadataAsync(s, _revision);
    }

    private void Simple_Toggled(object sender, RoutedEventArgs e) { if (IsLoaded) UpdateActions(); }

    private void Details_Click(object sender, RoutedEventArgs e)
    {
        bool expand = TrackName.MaxLines != 0;
        TrackName.MaxLines = Artist.MaxLines = expand ? 0 : 2;
        ToolTipService.SetToolTip(TitleButton, expand ? "收起曲目信息" : "展开曲目信息");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(TitleButton,
            expand ? "按下收起标题和艺人" : "按下展开标题和艺人");
        MotionFx.Fade(TrackName, .65f);
    }
}
