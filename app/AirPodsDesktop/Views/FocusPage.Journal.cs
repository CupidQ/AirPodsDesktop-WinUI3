using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Entry = AirPodsDesktop.Services.ListeningTimer.Entry;

namespace AirPodsDesktop.Views;

public sealed partial class FocusPage
{
    private Entry? _newest;
    private long _minute;
    private void RenderJournal(bool force = false)
    {
        Review.Visibility = Timer.Journal ? Visibility.Visible : Visibility.Collapsed;
        if (!Timer.Journal || (!force && _minute == DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 && _newest == Timer.Log.LastOrDefault())) return;
        _minute = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60;
        _newest = Timer.Log.LastOrDefault();
        IEnumerable<Entry> entries = Timer.Log.Reverse();
        entries = entries.Where(r => r.Subject.Contains(Query.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        var now = DateTimeOffset.Now;
        entries = Period.SelectedIndex switch
        {
            1 => entries.Where(r => r.End.LocalDateTime.Date == now.LocalDateTime.Date),
            2 => entries.Where(r => r.End >= now.AddHours(-1)),
            _ => entries
        };
        entries = SortRounds.SelectedIndex switch
        {
            1 => entries.OrderByDescending(r => r.Milliseconds),
            2 => entries.OrderBy(r => r.Subject),
            _ => entries
        };
        RoundList.ItemsSource = entries.ToArray();
    }
    private void Query_Changed(object sender, TextChangedEventArgs e) { if (IsLoaded) RenderJournal(true); }
    private void Review_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded) RenderJournal(true); }
}
