using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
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

    private Mark? _chapter;
    private void RefreshChapter()
    {
        var span = _private ? null : ChapterLayout.Current(_marks, _moment, _length);
        var now = span?.Start;
        Chapter.Visibility = ChapterProgress.Visibility = now == null ? Visibility.Collapsed : Visibility.Visible;
        if (span is { } section) ChapterProgress.Value = section.PercentAt(_moment);
        if (now != _chapter)
        {
            _chapter = now;
            Chapter.Text = now?.ToString() ?? "";
            if (now != null) MotionFx.Arrive(Chapter, y: 4);
        }
    }

}
