using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPage
{
    private StackPanel[] _sections = [];
    private int _selected = -1;
    private readonly double[] _offsets = new double[4];

    private void SetupSections()
    {
        _sections = [PlaybackPanel, PowerPanel, QuietPanel, DesktopPanel];
        SmallTabs.ItemsSource = AreaTabs.Items.Select(item => item.Text).ToArray();
        SmallTabs.SelectionChanged += (_, _) => SelectArea(SmallTabs.SelectedIndex);
        AreaTabs.SelectionChanged += (sender, _) =>
        {
            if (sender.SelectedItem != null) SelectArea(sender.Items.IndexOf(sender.SelectedItem));
        };
        SelectArea(0);
    }

    internal void SelectArea(int index)
    {
        if (index == _selected || index < 0 || index >= _sections.Length) return;
        if (_selected >= 0)
        {
            _offsets[_selected] = PageScroll.VerticalOffset;
            _sections[_selected].Visibility = Visibility.Collapsed;
        }
        _selected = index;
        AreaTabs.SelectedItem = AreaTabs.Items[index];
        SmallTabs.SelectedIndex = index;
        _sections[index].Visibility = Visibility.Visible;
        if (!IsLoaded) return;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!IsLoaded || index != _selected) return;
            PageScroll.ChangeView(null, _offsets[index], null, true);
            MotionFx.Arrive(_sections[index], y: 7, alpha: .65f);
        });
    }
}
