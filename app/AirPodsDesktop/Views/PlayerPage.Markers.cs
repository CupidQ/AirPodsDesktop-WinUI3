using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private readonly BookmarkBook _book = new();
    private IReadOnlyList<Mark> _marks => _book.Rows;
    private TimeSpan? _origin;
    private TimeSpan _moment, _length;
    private void ResetMarks()
    {
        Note.Text = "";
        FilterMarks.Text = "";
        _origin = null;
        NoteStatus.Text = "";
        _book.Reset();
        _moment = _length = TimeSpan.Zero;
        ShowMarks();
    }

    private void ShowMarks(Mark? select = null)
    {
        UndoEdit.IsEnabled = _book.CanUndo;
        RedoEdit.IsEnabled = _book.CanRedo;
        UndoStatus.Text = "";
        RefreshChapter();
        long? selected = select?.Id ?? (MarkList.SelectedItem as Mark)?.Id;
        MarkList.ItemsSource = _book.Filter(FilterMarks.Text);
        if (selected.HasValue) MarkList.SelectedItem = MarkList.Items.OfType<Mark>().FirstOrDefault(m => m.Id == selected);
        if (MarkList.SelectedItem is Mark visible && select != null) MarkList.ScrollIntoView(visible);
        if (select != null && MarkList.SelectedItem == null) NoteStatus.Text = "已保存，当前被关键词过滤";
        MarksCount.Text = MarkList.Items.Count == _marks.Count ? $"已使用 {_marks.Count} / {BookmarkBook.Limit}" :
            $"匹配 {MarkList.Items.Count} 条  ·  共 {_marks.Count} 条";
        bool empty = MarkList.Items.Count == 0;
        EmptyMarks.Text = _marks.Count == 0 ? "在喜欢的片段按 Ctrl+D 添加书签" : "没有符合条件的书签";
        EmptyMarks.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        MarkList.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        RemoveFilter.Visibility = string.IsNullOrWhiteSpace(FilterMarks.Text) ? Visibility.Collapsed : Visibility.Visible;
        Markers.Header = _marks.Count == 0 || _private ? "临时书签" : $"临时书签  ·  {_marks.Count}";
        DrawTicks();
    }

    private void AddMark(TimeSpan at)
    {
        if (_length <= TimeSpan.Zero || at < TimeSpan.Zero || at > _length) { Message.Text = "没有可用位置"; return; }
        if (_private || !Studio.Catalog.Enabled("bookmarks")) return;
        if (_book.Add(at, Note.Text) is not { } mark) { Message.Text = "已达书签容量或备注长度上限"; return; }
        Note.Text = "";
        Message.Text = "已标记 " + Stamp(mark.At);
        MotionFx.Pop(QuickMark);
        ShowMarks(mark);
        if (MarkList.SelectedItem == null) Message.Text = NoteStatus.Text;
    }

    private void Capture_Click(object sender, RoutedEventArgs e)
    {
        if (Current != null) Tick();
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
        if (_book.Rename(m, Note.Text) is not { } row) return;
        Note.Text = "";
        ShowMarks(row);
    }

    private void RemoveMark_Click(object sender, RoutedEventArgs e)
    {
        int index = MarkList.SelectedIndex;
        if (index < 0 || MarkList.SelectedItem is not Mark m || !_book.Remove(m)) return;
        ShowMarks();
        if (MarkList.Items.Count != 0) MarkList.SelectedIndex = Math.Min(index, MarkList.Items.Count - 1);
        else FilterMarks.Focus(FocusState.Keyboard);
        UndoStatus.Text = "已删除，可撤销";
    }

    private void UndoRemove_Click(object sender, RoutedEventArgs e)
    {
        if (_book.RestoreRemoved() is not { } row) return;
        ShowMarks(row);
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
        if (_private || !App.Media.CanReveal) return;
        var notes = MarkList.Items.OfType<Mark>().ToArray();
        if (notes.Length == 0) { NoteStatus.Text = "当前筛选下没有可复制的笔记"; return; }
        NoteStatus.Text = PrivateClipboard.Copy(string.Join(Environment.NewLine, notes.Select(m => m.ToString())))
            ? $"已复制 {notes.Length} 条笔记，不加入剪贴板历史" : "无法安全复制到剪贴板";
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
        var sorted = _marks.ToArray();
        NoteStatus.Text = string.Join(Environment.NewLine, sorted.Select((m,i)=>
            $"{i+1}. {m}   ·   {Stamp((i+1<sorted.Length?sorted[i+1].At:_length)-m.At)}"));
    }

    private void Combine_Click(object sender, RoutedEventArgs e)
    {
        int count = _book.Combine();
        if (count > 0) ShowMarks();
        NoteStatus.Text = count > 0 ? $"已合并 {count} 个同秒标记" : "没有可安全合并的同秒标记";
    }

    private void ForgetMarks_Click(object sender, RoutedEventArgs e)
    {
        ClearNotes.Hide();
        _book.Clear();
        ShowMarks();
        NoteStatus.Text = "笔记已清空，本曲内可撤销";
    }

    private void Ticks_SizeChanged(object sender, SizeChangedEventArgs args) => DrawTicks();

    private void DrawTicks()
    {
        if (TrackTicks == null) return;
        TrackTicks.Children.Clear();
        var show = !_private && MarkList.Items.Count > 0 && _length > TimeSpan.Zero && Markers.Visibility == Visibility.Visible;
        TrackTicks.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || TrackTicks.ActualWidth <= 0) return;
        var newest = _marks.Max(m => m.Id);
        foreach (var point in MarkList.Items.OfType<Mark>())
        {
            var selected = ReferenceEquals(MarkList.SelectedItem, point);
            var tick = new Button
            {
                Content = new FontIcon { Glyph = selected ? "\uE73E" : "\uE840", FontSize = selected ? 14 : 11 },
                Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
                Width = 20, Height = 18, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0
            };
            if (point.Id == newest) tick.Loaded += (_, _) => MotionFx.Pop(tick, 1.23f);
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
        SaveNote.IsEnabled = MarkList.SelectedItem is Mark;
        JumpToMark.IsEnabled = SaveNote.IsEnabled && Position.IsEnabled;
        if (MarkList.SelectedItem is Mark m) NoteStatus.Text = "已选中 " + m;
        else NoteStatus.Text = "";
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

    private void MoveTo(TimeSpan at)
    {
        if (MarkList.SelectedItem is not Mark row || _length <= TimeSpan.Zero)
        { NoteStatus.Text = "请先选中有效书签"; return; }
        var target = TimeSpan.FromTicks(Math.Clamp(at.Ticks, 0, _length.Ticks));
        if (_book.Move(row, target) is not { } changed) return;
        ShowMarks(changed);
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
        if (_book.RestoreMove() is not { } old) { NoteStatus.Text = "无可撤销的位置更改"; return; }
        ShowMarks(old);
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
        Markers.Header = _marks.Count == 0 || _private ? "临时书签" : $"临时书签  ·  {_marks.Count}";
        Markers.Visibility = QuickMark.Visibility = !_private && Studio.Catalog.Enabled("bookmarks")
            ? Visibility.Visible : Visibility.Collapsed;
        if (_private) Markers.IsExpanded = false;
        Grid.SetColumn(Privacy, QuickMark.Visibility == Visibility.Visible ? 1 : 0);
        Grid.SetColumnSpan(Privacy, QuickMark.Visibility == Visibility.Visible ? 1 : 2);
        Grid.SetColumnSpan(QuickMark, Privacy.Visibility == Visibility.Visible ? 1 : 2);
        DrawTicks();
    }

    private void UndoEdit_Click(object sender, RoutedEventArgs e)
    {
        if (!_book.Undo()) return;
        ShowMarks();
        UndoStatus.Text = "已撤销";
    }

    private void RedoEdit_Click(object sender, RoutedEventArgs e)
    {
        if (!_book.Redo()) return;
        ShowMarks();
        UndoStatus.Text = "已重做";
    }

    private void RemoveFilter_Click(object sender, RoutedEventArgs args)
    {
        FilterMarks.Text = "";
        FilterMarks.Focus(FocusState.Keyboard);
    }

    private async void MarkList_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (_private || MarkList.SelectedItem is not Mark selected) return;
        switch (e.Key)
        {
            case Windows.System.VirtualKey.Enter when Position.IsEnabled:
                e.Handled = true;
                await GoToAsync(selected.At);
                break;
            case Windows.System.VirtualKey.F2:
                e.Handled = true;
                EditNote_Click(this, new RoutedEventArgs());
                break;
            case Windows.System.VirtualKey.Delete:
                e.Handled = true;
                RemoveMark_Click(this, new RoutedEventArgs());
                break;
        }
    }

    private void NotesMenu_Opening(object sender, object args)
    {
        bool selected = MarkList.SelectedItem is Mark;
        MenuEditNote.IsEnabled = MenuRemoveMark.IsEnabled = MenuRange.IsEnabled = selected;
        MenuMoveMark.IsEnabled = selected && _length > TimeSpan.Zero;
        MenuMovePreview.IsEnabled = selected && _seeking;
        MenuFromSlider.IsEnabled = _seeking && _marks.Count < BookmarkBook.Limit;
        MenuPreviewMark.IsEnabled = selected && Position.IsEnabled;
        MenuUndoRemove.IsEnabled = _book.Removed != null && _marks.Count < BookmarkBook.Limit;
        MenuRestoreMove.IsEnabled = _book.CanRestoreMove;
        MenuCombine.IsEnabled = _marks.Count > 1;
        MenuCopyNotes.IsEnabled = !_private && MarkList.Items.Count > 0;
    }
}
