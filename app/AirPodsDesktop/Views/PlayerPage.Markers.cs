using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private sealed record Mark(TimeSpan At, string Note)
    {
        public override string ToString() => $"{Stamp(At)}    {Note}";
    }

    private readonly List<Mark> _marks = [];
    private Mark? _removed;
    private TimeSpan? _origin;
    private TimeSpan _moment, _length;
    private void ResetMarks()
    {
        Note.Text = "";
        _removed = null;
        _lastMove = _moved = null;
        FilterMarks.Text = "";
        _origin = null;
        NoteStatus.Text = "";
        _marks.Clear();
        _moment = _length = TimeSpan.Zero;
        ShowMarks();
    }

    private void ShowMarks()
    {
        RefreshChapter();
        var selected = MarkList.SelectedItem;
        DrawTicks();
        MarkList.ItemsSource = _marks.Where(x=>x.Note.Contains(FilterMarks.Text.Trim(), StringComparison.OrdinalIgnoreCase)).OrderBy(m => m.At).ToArray();
        if (selected is Mark row && MarkList.Items.Contains(row)) MarkList.SelectedItem = row;
        MarksCount.Text = $"当前列表 {MarkList.Items.Count} 条  ·  已使用 {_marks.Count} / 80";
        DrawTicks();
    }

    private void AddMark(TimeSpan at)
    {
        if (_length <= TimeSpan.Zero || at < TimeSpan.Zero || at > _length) { Message.Text = "没有可用位置"; return; }
        if (_marks.Count >= 80) { Message.Text = "已达 80 条上限"; return; }
        var mark = new Mark(at, Note.Text.Trim());
        Note.Text = "";
        _marks.Add(mark);
        Message.Text = "已标记 " + Stamp(mark.At);
        MotionFx.Pop(QuickMark);
        ShowMarks();
        if (MarkList.Items.Contains(mark))
        {
            MarkList.SelectedItem = mark;
            MarkList.ScrollIntoView(mark);
        }
        else Message.Text = "已保存，当前被关键词过滤";
    }

    private void Capture_Click(object sender, RoutedEventArgs e)
    {
        AddMark(_moment);
    }

    private async Task GoToAsync(TimeSpan value)
    {
        if (_length <= TimeSpan.Zero) { Message.Text = "当前内容未报告长度"; return; }
        await Command(async session =>
        {
            var latest = WindowsTimeline.Read(session);
            if (latest.Start != _timeline.Start || latest.Duration != _timeline.Duration) return false;
            if (latest.SeekTo(value) is not { } ticks) return false;
            var origin = latest.Position;
            var revision = _revision;
            bool ok = await session.TryChangePlaybackPositionAsync(ticks);
            if (ok && revision == _revision)
            {
                _origin = origin;
                _seeking = false;
            }
            return ok;
        });
    }

    private async void Recall_Click(object sender, RoutedEventArgs e)
    {
        if (MarkList.SelectedItem is Mark m) await GoToAsync(m.At);
    }

    private void FromSlider_Click(object sender, RoutedEventArgs e)
    {
        if (!_seeking) { NoteStatus.Text = "先在进度条上预览要标记的位置"; return; }
        AddMark(_timeline.AtPercent(Position.Value));
    }

    private void RenameMark_Click(object sender, RoutedEventArgs e)
    {
        if (MarkList.SelectedItem is not Mark m) return;
        var index = _marks.IndexOf(m);
        _marks[index] = m with { Note = Note.Text.Trim() };
        Note.Text = "";
        ShowMarks();
        MarkList.SelectedItem = _marks[index];
    }

    private void RemoveMark_Click(object sender, RoutedEventArgs e)
    {
        if (MarkList.SelectedItem is Mark m) { _removed = m; _marks.Remove(m); ShowMarks(); }
    }

    private void UndoRemove_Click(object sender, RoutedEventArgs e)
    {
        if (_removed == null || _marks.Count >= 80) return;
        _marks.Add(_removed);
        _removed = null;
        ShowMarks();
    }

    private async void Earlier_Click(object sender, RoutedEventArgs e)
    {
        var point = MarkList.Items.OfType<Mark>().Where(x=>x.At < _moment-TimeSpan.FromSeconds(1)).MaxBy(x=>x.At);
        if (point != null) await GoToAsync(point.At);
        else Message.Text = "前面没有标记";
    }

    private async void Later_Click(object sender, RoutedEventArgs e)
    {
        var point = MarkList.Items.OfType<Mark>().Where(x=>x.At > _moment+TimeSpan.FromSeconds(1)).MinBy(x=>x.At);
        if (point != null) await GoToAsync(point.At);
        else Message.Text = "后面没有标记";
    }

    private void FilterMarks_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) ShowMarks();
    }

    private void CopyNotes_Click(object sender, RoutedEventArgs e)
    {
        var notes = MarkList.Items.OfType<Mark>().ToArray();
        if (notes.Length == 0) return;
        try
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(string.Join(Environment.NewLine, notes.Select(m=>m.ToString())));
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            Message.Text = $"已复制 {notes.Length} 条时间笔记";
        }
        catch { Message.Text = "无法访问剪贴板"; }
    }

    private async void TimeInputGo_Click(object sender, RoutedEventArgs e)
    {
        var parts = TimeInput.Text.Trim().Replace('：', ':').Split(':');
        if (parts.Length == 3 && int.TryParse(parts[0], out var hours) && hours is >= 0 and <= 999 &&
            int.TryParse(parts[1], out var mins) && mins is >= 0 and <= 59)
            parts = [(hours * 60 + mins).ToString(), parts[2]];
        if (parts.Length != 2 || !int.TryParse(parts[0], out var min) || min is < 0 or > 100000 ||
            !int.TryParse(parts[1], out var sec) || sec is < 0 or > 59)
        { Message.Text = "请使用 分:秒 或 时:分:秒"; return; }
        var target = TimeSpan.FromSeconds(min * 60 + sec);
        if (target > _length) { Message.Text = "超出当前播放时长"; return; }
        await GoToAsync(target);
    }

    private async void Origin_Click(object sender, RoutedEventArgs e)
    {
        if (_origin is { } at) await GoToAsync(at);
    }

    private async void SkipBy_Click(object sender, RoutedEventArgs e)
    {
        if (double.IsFinite(OffsetSeconds.Value)) await GoToAsync(_moment + TimeSpan.FromSeconds(OffsetSeconds.Value));
    }

    private async void ReplayBy_Click(object sender, RoutedEventArgs e)
    {
        if (double.IsFinite(OffsetSeconds.Value)) await GoToAsync(_moment - TimeSpan.FromSeconds(OffsetSeconds.Value));
    }

    private async void Tail_Click(object sender, RoutedEventArgs e)
    {
        await GoToAsync(_length - TimeSpan.FromMinutes(1));
    }

    private void Range_Click(object sender, RoutedEventArgs e)
    {
        if (MarkList.SelectedItem is not Mark m) return;
        var end = _marks.Where(x=>x.At > m.At).MinBy(x=>x.At)?.At ?? _length;
        NoteStatus.Text = $"至下一标记或片尾还剩 {Stamp(end-m.At)}";
    }

    private void Timeline_Click(object sender, RoutedEventArgs e)
    {
        var sorted = _marks.OrderBy(m=>m.At).ToArray();
        NoteStatus.Text = string.Join(Environment.NewLine, sorted.Select((m,i)=>
            $"{i+1}. {m}   ·   {Stamp((i+1<sorted.Length?sorted[i+1].At:_length)-m.At)}"));
    }

    private void Combine_Click(object sender, RoutedEventArgs e)
    {
        var merged = _marks.GroupBy(m=>(long)m.At.TotalSeconds).Select(g=>
            new Mark(g.Min(m=>m.At), string.Join(" / ",g.Select(m=>m.Note).Where(x=>x.Length>0).Distinct()))).ToList();
        _marks.Clear();
        _marks.AddRange(merged);
        ShowMarks();
    }

    private void ForgetMarks_Click(object sender, RoutedEventArgs e)
    {
        ClearNotes.Hide();
        ResetMarks();
        Tick();
    }

    private void Ticks_SizeChanged(object sender, SizeChangedEventArgs args) => DrawTicks();

    private void DrawTicks()
    {
        if (TrackTicks == null) return;
        TrackTicks.Children.Clear();
        var show = !_private && MarkList.Items.Count > 0 && _length > TimeSpan.Zero && Markers.Visibility == Visibility.Visible;
        TrackTicks.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || TrackTicks.ActualWidth <= 0) return;
        foreach (var point in MarkList.Items.OfType<Mark>())
        {
            var selected = ReferenceEquals(MarkList.SelectedItem, point);
            var tick = new Button
            {
                Content = new FontIcon { Glyph = selected ? "\uE73E" : "\uE840", FontSize = selected ? 14 : 11 },
                Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
                Width = 20, Height = 18, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0
            };
            if (point == _marks[^1]) tick.Loaded += (_, _) => MotionFx.Pop(tick, 1.23f);
            TrackTicks.Children.Add(tick);
            Canvas.SetLeft(tick, Math.Max(0, TrackTicks.ActualWidth - 20) * Math.Clamp(point.At / _length, 0, 1));
            ToolTipService.SetToolTip(tick, point.ToString());
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tick, point.ToString());
            tick.Click += async (_, _) => await GoToAsync(point.At);
        }
    }

    private void Mark_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        DrawTicks();
        if (MarkList.SelectedItem is Mark m) NoteStatus.Text = "已选中 " + m;
    }

    private Mark? _chapter;
    private void RefreshChapter()
    {
        var now = _private ? null : _marks.Where(m => m.At <= _moment).MaxBy(m => m.At);
        Chapter.Visibility = now == null || _private ? Visibility.Collapsed : Visibility.Visible;
        ChapterProgress.Visibility = Chapter.Visibility;
        if (now != null)
        {
            var end = _marks.Where(m => m.At > now.At).MinBy(m => m.At)?.At ?? _length;
            ChapterProgress.Value = end <= now.At ? 100 : Math.Clamp(100d * ((_moment - now.At) / (end - now.At)), 0, 100);
        }
        if (now != _chapter)
        {
            _chapter = now;
            Chapter.Text = now?.ToString() ?? "";
            if (now != null) MotionFx.Arrive(Chapter, y: 4);
        }
    }

    private void EditNote_Click(object sender, RoutedEventArgs e)
    {
        if (MarkList.SelectedItem is not Mark row) { NoteStatus.Text = "请先选中书签"; return; }
        Note.Text = row.Note;
        DispatcherQueue.TryEnqueue(() => { Note.Focus(FocusState.Keyboard); Note.SelectAll(); });
    }

    private Mark? _lastMove;
    private Mark? _moved;
    private void MoveTo(TimeSpan at)
    {
        if (MarkList.SelectedItem is not Mark row || _length <= TimeSpan.Zero)
        { NoteStatus.Text = "请先选中有效书签"; return; }
        var index = _marks.IndexOf(row);
        if (index < 0) return;
        _lastMove = row;
        _moved = row with { At = TimeSpan.FromTicks(Math.Clamp(at.Ticks, 0, _length.Ticks)) };
        _marks[index] = _moved;
        ShowMarks();
        MarkList.SelectedItem = _moved;
    }

    private void MoveMark_Click(object sender, RoutedEventArgs e)
    {
        MoveTo(_moment);
    }

    private void MovePreview_Click(object sender, RoutedEventArgs e)
    {
        if (_seeking) MoveTo(_timeline.AtPercent(Position.Value));
        else NoteStatus.Text = "先拖动播放滑块，再移动书签";
    }

    private void RestoreMove_Click(object sender, RoutedEventArgs e)
    {
        if (_lastMove == null || _moved == null || !_marks.Contains(_moved)) { NoteStatus.Text = "无可撤销的位置更改"; return; }
        _marks[_marks.IndexOf(_moved)] = _lastMove;
        ShowMarks();
        MarkList.SelectedItem = _lastMove;
        _lastMove = _moved = null;
    }

    private void SelectChapter_Click(object sender, RoutedEventArgs e)
    {
        if (_chapter == null) { NoteStatus.Text = "当前进度前还没有书签"; return; }
        FilterMarks.Text = "";
        MarkList.SelectedItem = _chapter;
        MarkList.ScrollIntoView(_chapter);
    }

    private void PreviewMark_Click(object sender, RoutedEventArgs e)
    {
        if (MarkList.SelectedItem is not Mark row || _length <= TimeSpan.Zero) { NoteStatus.Text = "请先选中书签"; return; }
        if (!Position.IsEnabled) { NoteStatus.Text = "当前播放器不支持定位"; return; }
        _seeking = true;
        Position.Value = Math.Clamp(100 * (row.At / _length), 0, 100);
        PreviewClock();
        MotionFx.Pop(SeekPanel);
        Seek.Focus(FocusState.Keyboard);
    }

    private void FillTime_Click(object sender, RoutedEventArgs e) { TimeInput.Text = Stamp(_moment); TimeInput.Focus(FocusState.Keyboard); }

    private void TimeInput_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        e.Handled = true;
        TimeInputGo_Click(sender, e);
    }

    private void ApplyBookmarkPrivacy()
    {
        Markers.Visibility = QuickMark.Visibility = !_private && Studio.Catalog.Enabled("bookmarks")
            ? Visibility.Visible : Visibility.Collapsed;
        if (_private) Markers.IsExpanded = false;
        Grid.SetColumn(Privacy, QuickMark.Visibility == Visibility.Visible ? 1 : 0);
        Grid.SetColumnSpan(Privacy, QuickMark.Visibility == Visibility.Visible ? 1 : 2);
        Grid.SetColumnSpan(QuickMark, Privacy.Visibility == Visibility.Visible ? 1 : 2);
        DrawTicks();
    }
}
