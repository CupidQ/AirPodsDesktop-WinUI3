using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class FocusPage
{
    private void Mini_Click(object sender, RoutedEventArgs e)
    {
        if (App.MainWindow is MainWindow window) window.OpenFocusMini();
    }

    private void Stage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool stack = e.NewSize.Width < 550;
        Dial.Width = Dial.Height = Math.Clamp(e.NewSize.Width - 32, 120, stack ? 164 : 176);
        MiniLabel.Visibility = e.NewSize.Width < 390 ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumnSpan(Dial, stack ? 2 : 1);
        Grid.SetColumn(Session, stack ? 0 : 1);
        Grid.SetRow(Session, stack ? 1 : 0);
        Grid.SetColumnSpan(Session, stack ? 2 : 1);
        Stage.RowSpacing = stack ? 16 : 0;
        Stage.ColumnSpacing = stack ? 0 : 24;
        Stage.Padding = stack ? new Thickness(14, 16, 14, 16) : new Thickness(24, 20, 24, 20);
        Session.HorizontalAlignment = stack ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
    }

    private (int Total, int Completed, int Active) _rounds;

    private void RenderRounds()
    {
        int count = Timer.Active ? Timer.Rounds : ReadPlan(out var p) ? p.Rounds : 0;
        int done = Timer.Active ? Timer.Round - (Timer.Resting ? 0 : 1) : Timer.Duration > 0 ? count : 0;
        int current = Timer.Active && !Timer.Resting ? Timer.Round - 1 : -1;
        if (_rounds == (count, done, current)) return;
        _rounds = (count, done, current);
        RoundsTrack.Visibility = count > 1 ? Visibility.Visible : Visibility.Collapsed;
        RoundsTrack.Children.Clear();
        RoundsTrack.ColumnDefinitions.Clear();
        if (count <= 1) return;
        for (int i = 0; i < count; i++)
        {
            RoundsTrack.ColumnDefinitions.Add(new ColumnDefinition());
            var segment = new Border
            {
                Background = Ring.Foreground,
                CornerRadius = new CornerRadius(3),
                Opacity = i < done ? 1 : i == current ? .65 : .2
            };
            Grid.SetColumn(segment, i);
            RoundsTrack.Children.Add(segment);
        }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(RoundsTrack, $"已完成 {done} 轮，共 {count} 轮");
    }
}
