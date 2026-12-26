using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Entry = AirPodsDesktop.Services.ListeningTimer.Entry;

namespace AirPodsDesktop.Views;

public sealed partial class FocusPage
{
    private Entry? _newest;
    private void RenderJournal(bool force = false)
    {
        Review.Visibility = Timer.Journal ? Visibility.Visible : Visibility.Collapsed;
        if (!Timer.Journal || (!force && _newest == Timer.Log.LastOrDefault())) return;
        _newest = Timer.Log.LastOrDefault();
        IEnumerable<Entry> entries = Timer.Log.Reverse();
        RoundList.ItemsSource = entries.ToArray();
    }
}
