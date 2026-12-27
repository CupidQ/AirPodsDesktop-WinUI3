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

    private static bool Inside(DependencyObject? element, DependencyObject container)
    {
        for (var current = element; current != null; current = VisualTreeHelper.GetParent(current))
            if (ReferenceEquals(current, container)) return true;
        return false;
    }

    private WeakReference<FrameworkElement>? _lastContentFocus;

    private void MoveRegion(bool reverse)
    {
        if (RootGrid.XamlRoot == null) return;
        var popups = VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot);
        for (int i = 0; i < popups.Count; i++)
            if (popups[i].IsOpen && popups[i].Child is not ToolTip) return;
        var active = FocusManager.GetFocusedElement(RootGrid.XamlRoot) as DependencyObject;
        if (_restoreBounds.HasValue)
        {
            if (_miniMode == 1)
            {
                if (Inside(active, Transport)) MoreButton.Focus(FocusState.Keyboard);
                else Transport.Focus(FocusState.Keyboard);
            }
            else if (Inside(active, BottomBar)) FocusMiniMode();
            else if (!Transport.Focus(FocusState.Keyboard)) MoreButton.Focus(FocusState.Keyboard);
            return;
        }
        int current = Inside(active, BottomBar) ? 2 : Inside(active, ContentFrame) ? 1 : 0;
        if (current == 1 && active is FrameworkElement focus) _lastContentFocus = new(focus);
        int target = (current + (reverse ? 2 : 1)) % 3;
        if (target == 0) { FocusSearch(); return; }
        if (NavView.DisplayMode != NavigationViewDisplayMode.Expanded) NavView.IsPaneOpen = false;
        if (target == 1)
        {
            if (_lastContentFocus?.TryGetTarget(out var remembered) == true && remembered.IsLoaded &&
                Inside(remembered, ContentFrame) && remembered.Focus(FocusState.Keyboard)) return;
            if (FocusManager.FindFirstFocusableElement(ContentFrame) is UIElement first &&
                first.Focus(FocusState.Keyboard)) return;
        }
        if (!Transport.Focus(FocusState.Keyboard)) MoreButton.Focus(FocusState.Keyboard);
    }
}
