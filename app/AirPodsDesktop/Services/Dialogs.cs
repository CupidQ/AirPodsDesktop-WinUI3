using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Services;

/// <summary>Confirmation surface for local changes. Never replace another active dialog.</summary>
internal static class Dialogs
{
    private static bool _confirming;

    internal static async Task<bool> Confirm(FrameworkElement owner, string title, string details, string accept)
    {
        if (_confirming || !owner.IsLoaded || owner.XamlRoot == null) return false;
        var dialog = new ContentDialog
        {
            XamlRoot = owner.XamlRoot, RequestedTheme = owner.ActualTheme,
            Title = title, DefaultButton = ContentDialogButton.Close,
            Content = new ScrollViewer
            {
                MaxHeight = Math.Max(96, Math.Min(360, owner.XamlRoot.Size.Height - 200)),
                Content = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap }
            },
            PrimaryButtonText = accept, CloseButtonText = "取消"
        };
        _confirming = true;
        void Sync(FrameworkElement source, object args) => dialog.RequestedTheme = source.ActualTheme;
        owner.ActualThemeChanged += Sync;
        try { return await dialog.ShowAsync() == ContentDialogResult.Primary && owner.IsLoaded; }
        finally
        {
            owner.ActualThemeChanged -= Sync;
            _confirming = false;
        }
    }
}
