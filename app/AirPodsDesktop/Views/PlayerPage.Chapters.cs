using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private void HighlightTicks()
    {
        if (TrackTicks.Visibility != Visibility.Visible) return;
        var chosen = MarkList.SelectedItem as Mark;
        foreach (var tick in TrackTicks.Children.OfType<Button>())
        {
            if (tick.Tag is not ChapterGroup group) continue;
            bool selected = chosen != null && group.Items.Contains(chosen);
            bool active = _chapter != null && group.Items.Contains(_chapter);
            var next = (Style)Application.Current.Resources[selected ? "PrimaryButtonStyle" :
                active ? "ActiveChapterStyle" : "SubtleButtonStyle"];
            if (tick.Style != next) tick.Style = next;
            AutomationProperties.SetItemStatus(tick, selected ? "已选中" : active ? "当前章节" : "");
        }
    }

    private void Ticks_SizeChanged(object sender, SizeChangedEventArgs args) => DrawTicks();

    private long? _addedMark;
    private void DrawTicks()
    {
        if (TrackTicks == null) return;
        CloseChapterMenu();
        var show = !_private && MarkList.Items.Count > 0 && _length > TimeSpan.Zero && Markers.Visibility == Visibility.Visible;
        TrackTicks.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) { _addedMark = null; TrackTicks.Children.Clear(); return; }
        var groups = ChapterLayout.Arrange(MarkList.Items.OfType<Mark>(), _length, TrackTicks.ActualWidth);
        while (TrackTicks.Children.Count > groups.Count) TrackTicks.Children.RemoveAt(TrackTicks.Children.Count - 1);
        for (int i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            if (TrackTicks.Children.Count == i)
            {
                var created = new Button
                {
                    Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
                    Width = ChapterLayout.Target, Height = ChapterLayout.Target,
                    CornerRadius = new CornerRadius(16), Padding = new Thickness(0), MinWidth = 0, MinHeight = 0
                };
                created.Click += Tick_Click;
                TrackTicks.Children.Add(created);
            }
            var button = (Button)TrackTicks.Children[i];
            Canvas.SetLeft(button, group.Left);
            if (button.Tag is ChapterGroup previous && previous.Items.SequenceEqual(group.Items)) continue;
            button.Tag = group;
            if (_addedMark is { } newest && group.Items.Any(m => m.Id == newest))
            {
                _addedMark = null;
                MotionFx.Pop(button, 1.07f);
            }
            var first = group.Items[0];
            bool multiple = group.Items.Count > 1;
            button.Content = multiple ? group.Items.Count.ToString() : new FontIcon { Glyph = "\uE840", FontSize = 13 };
            string description = multiple ? $"{group.Items.Count} 条书签  ·  {RangeLabel(group.Items)}" : first.ToString();
            ToolTipService.SetToolTip(button, description);
            AutomationProperties.SetName(button, description);
            AutomationProperties.SetHelpText(button, multiple ? "打开这一组，再选择书签" :
                "可定位时直接跳转，否则选中笔记");
        }
        HighlightTicks();
    }

    private async void Tick_Click(object sender, RoutedEventArgs args)
    {
        if (_private || sender is not Button { Tag: ChapterGroup group } button) return;
        if (group.Items.Count == 1) await ActivateMarkAsync(group.Items[0]);
        else ShowGroup(button, group.Items);
    }

    private static string RangeLabel(IReadOnlyList<Mark> items)
    {
        var first = Stamp(items[0].At);
        var last = Stamp(items[^1].At);
        return first == last ? first : $"{first} – {last}";
    }

    private Flyout? _chapterMenu;

    private void CloseChapterMenu()
    {
        var menu = _chapterMenu;
        _chapterMenu = null;
        if (menu?.Content is ListView list) list.ItemsSource = null;
        menu?.Hide();
    }

    private void ShowGroup(Button button, IReadOnlyList<Mark> items)
    {
        _chapterMenu?.Hide();
        var choices = new ListView
        {
            ItemsSource = items, SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true,
            MaxHeight = 252, Width = Math.Clamp(ActualWidth - 104, 192, 330)
        };
        var label = $"{items.Count} 条书签  ·  {RangeLabel(items)}";
        choices.Header = new TextBlock { Text = label, Style = (Style)Application.Current.Resources["SecondaryTextStyle"] };
        AutomationProperties.SetName(choices, "选择书签 " + label);
        var menu = _chapterMenu = new Flyout { Content = choices };
        menu.Opened += (_, _) =>
        {
            if (_private || !ReferenceEquals(_chapterMenu, menu)) return;
            if (MarkList.SelectedItem is Mark selected && items.Contains(selected)) choices.ScrollIntoView(selected);
            if (button.FocusState == FocusState.Keyboard) choices.Focus(FocusState.Keyboard);
        };
        choices.ItemClick += async (_, args) =>
        {
            if (!ReferenceEquals(_chapterMenu, menu) || args.ClickedItem is not Mark mark || !items.Contains(mark)) return;
            menu.Hide();
            await ActivateMarkAsync(mark);
        };
        menu.Closed += (_, _) =>
        {
            choices.ItemsSource = null;
            if (ReferenceEquals(_chapterMenu, menu)) _chapterMenu = null;
        };
        menu.ShowAt(button);
    }

    private async Task StepChapterAsync(bool forward)
    {
        var rows = MarkList.Items.OfType<Mark>();
        var target = ChapterLayout.Adjacent(rows, _moment, forward);
        if (target != null) await ActivateMarkAsync(target);
        else Message.Text = forward ? "后面没有标记" : "前面没有标记";
    }

    private async Task ActivateMarkAsync(Mark mark)
    {
        if (!IsLoaded || !_surfaceVisible || _private || !App.Media.CanReveal || !_marks.Contains(mark)) return;
        MarkList.SelectedItem = mark;
        if (Position.IsEnabled)
        {
            await GoToAsync(mark.At);
            return;
        }
        Markers.IsExpanded = true;
        MarkList.ScrollIntoView(mark);
        MarkList.Focus(FocusState.Programmatic);
        NoteStatus.Text = "已选中笔记，当前播放器不允许跳转";
    }

    private Mark? _chapter;
    private void RefreshChapter()
    {
        var span = _private ? null : ChapterLayout.Current(_marks, _moment, _length);
        var now = span?.Start;
        ChapterButton.Visibility = ChapterProgress.Visibility = now == null ? Visibility.Collapsed : Visibility.Visible;
        if (span is { } section) ChapterProgress.Value = section.PercentAt(_moment);
        if (now == null) ChapterProgress.Value = 0;
        if (now != _chapter)
        {
            _chapter = now;
            HighlightTicks();
            Chapter.Text = now == null ? "" : now.Note.Length == 0 ? $"章节  ·  {Stamp(now.At)}" : now.ToString();
            AutomationProperties.SetName(ChapterButton, now == null ? "" : "查看当前章节 " + Chapter.Text);
            if (now != null) MotionFx.Arrive(Chapter, y: 4);
        }
    }


    private void UpdateMarkNavigation()
    {
        if (_private || MarkList.Items.Count == 0) return;
        var first = (Mark)MarkList.Items[0];
        var last = (Mark)MarkList.Items[MarkList.Items.Count - 1];
        BackMark.IsEnabled = _moment >= first.At && _moment - first.At >= TimeSpan.FromSeconds(1);
        NextMark.IsEnabled = last.At > _moment;
    }
}
