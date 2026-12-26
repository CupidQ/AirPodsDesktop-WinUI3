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
}
