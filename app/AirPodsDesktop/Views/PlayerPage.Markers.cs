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
    private TimeSpan _moment, _length;
    private void ResetMarks()
    {
        Note.Text = "";
        _marks.Clear();        _marks.Clear();
        _moment = _length = TimeSpan.Zero;
        ShowMarks();
    }

    private void ShowMarks()
    {
        MarkList.ItemsSource = _marks.OrderBy(m => m.At).ToArray();
    }

    private void AddMark(TimeSpan at)
    {
        if (_length <= TimeSpan.Zero || at < TimeSpan.Zero || at > _length) { Message.Text = "没有可用位置"; return; }
        if (_marks.Count >= 80) { Message.Text = "已达 80 条上限"; return; }
        var mark = new Mark(at, Note.Text.Trim());
        Note.Text = "";
        _marks.Add(mark);
        ShowMarks();
        MarkList.SelectedItem = mark;
        MarkList.ScrollIntoView(mark);
    }

    private void Capture_Click(object sender, RoutedEventArgs e)
    {
        AddMark(_moment);
    }
}
