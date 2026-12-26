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
    }

}
