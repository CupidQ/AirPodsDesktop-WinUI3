using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class FocusPage : Page
{
    private static ListeningTimer Timer => App.Timer;

    public FocusPage()
    {
        InitializeComponent();
        Loaded += (_, _) => { Timer.Changed += Update; Update(); };
        Unloaded += (_, _) => Timer.Changed -= Update;
    }

    private void Launch_Click(object sender, RoutedEventArgs e)
    {
        if (Studio.Catalog.Enabled("focus")) Timer.Start(25, Environment.TickCount64);
    }

    private void Update()
    {
        Phase.Text = Timer.Active ? "正在专注" : Timer.Duration > 0 ? "专注完成" : "准备好了";
        Time.Text = Timer.Duration > 0 ? Timer.Clock : "25:00";
        Launch.IsEnabled = !Timer.Active;
    }
}
