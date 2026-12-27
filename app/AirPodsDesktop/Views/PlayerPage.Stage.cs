using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class PlayerPage
{
    private void Stage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var layout = PlayerLayout.ForWidth(e.NewSize.Width);
        bool wide = layout.SideBySide;
        Grid.SetColumnSpan(Jacket, wide ? 1 : 2);
        Grid.SetColumn(TrackPanel, wide ? 1 : 0);
        Grid.SetColumnSpan(TrackPanel, wide ? 1 : 2);
        Grid.SetRow(TrackPanel, wide ? 0 : 1);
        Jacket.Height = Jacket.Width = layout.CoverSize;
        var text = wide ? TextAlignment.Left : TextAlignment.Center;
        TitleButton.HorizontalContentAlignment = wide ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        TrackName.TextAlignment = Artist.TextAlignment = PlaybackState.TextAlignment = text;
        TrackName.FontSize = layout.Compact ? 22 : 26;
        TransportRow.Spacing = layout.Compact ? 4 : 14;
    }

    private void PlayerHeader_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 430;
        Grid.SetColumn(SourceBar, narrow ? 0 : 1);
        Grid.SetColumnSpan(SourceBar, narrow ? 2 : 1);
        Grid.SetRow(SourceBar, narrow ? 1 : 0);
        SourceBar.Width = narrow ? double.NaN : Math.Min(326, e.NewSize.Width * .55);
    }

    private void PresentSource(bool active)
    {
        ActiveSource.Visibility = SourceTools.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        NoSource.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        Sources.IsEnabled = active || Sources.Items.Count != 0;
        if (active && IsLoaded && _surfaceVisible) _clock.Start();
        else _clock.Stop();
    }

    private void SyncSeeking(bool canSeek)
    {
        bool hasTimeline = _length > TimeSpan.Zero;
        QuickMark.IsEnabled = hasTimeline;
        Seek.IsEnabled = Position.IsEnabled = canSeek && hasTimeline;
        JumpToMark.IsEnabled = Position.IsEnabled && MarkList.SelectedItem is Mark;
        Position.Visibility = hasTimeline ? Visibility.Visible : Visibility.Collapsed;
        if (!Position.IsEnabled && !_busy) _seeking = false;
    }

    private void SetTint(SleeveTint tint)
    {
        StageTint.Visibility = MotionFx.HighContrast ? Visibility.Collapsed : Visibility.Visible;
        TintColor.Color = Windows.UI.Color.FromArgb(31, tint.Red, tint.Green, tint.Blue);
        TintEnd.Color = Windows.UI.Color.FromArgb(0, tint.Red, tint.Green, tint.Blue);
    }
}
