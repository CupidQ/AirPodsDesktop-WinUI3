using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{
    private void ShowSettingsStatus()
    {
        var store = App.Preferences;
        SettingsStatus.Text = store.Message;
        if (store.Status != PreferenceStore.State.Ready) Recovery.IsExpanded = true;
    }
}
