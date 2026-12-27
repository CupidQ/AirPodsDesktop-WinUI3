using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private bool DialogOpen()
    {
        if (RootGrid.XamlRoot == null) return false;
        var popups = VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot);
        for (int i = 0; i < popups.Count; i++)
            if (popups[i].IsOpen && popups[i].Child is ContentDialog) return true;
        return false;
    }

    private void Shortcut(VirtualKey key, Action run, VirtualKeyModifiers modifiers = VirtualKeyModifiers.Control)
    {
        var shortcut = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        shortcut.Invoked += (_, args) =>
        {
            if (_exiting || !RootGrid.IsLoaded || DialogOpen()) return;
            args.Handled = true;
            run();
        };
        RootGrid.KeyboardAccelerators.Add(shortcut);
    }

    private void FocusSearch()
    {
        if (_restoreBounds.HasValue) ToggleMini();
        NavView.IsPaneOpen = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_exiting && !_restoreBounds.HasValue && !DialogOpen() && NavView.IsPaneOpen)
                Search.Focus(FocusState.Keyboard);
        });
    }
}
