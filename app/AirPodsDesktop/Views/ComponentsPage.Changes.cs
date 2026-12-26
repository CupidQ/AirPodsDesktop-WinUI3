using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class ComponentsPage
{
    private string[]? _previous;
    private async void Apply(IEnumerable<string> disabled, bool batch = true)
    {
        try
        {
            var previous = App.Options.DisabledModules;
            var next = disabled.Distinct().Order(StringComparer.Ordinal).ToArray();
            if (batch && !await Confirm(previous, next)) return;
            App.SaveOptions(App.Options with { DisabledModules = next });
            _previous = previous;
            Undo.IsEnabled = true;
            Feedback.IsOpen = false;
        }
        catch (Exception ex)
        {
            Feedback.Severity = InfoBarSeverity.Error;
            Feedback.Message = ex.Message;
            Feedback.IsOpen = true;
        }
        finally { DispatcherQueue.TryEnqueue(Render); }
    }

    private async Task<bool> Confirm(string[] previous, string[] next)
    {
        var lines = Catalog.Modules.Select(m => ModulePolicy.Describe(m.Id, m.Name, previous, next))
            .Where(line => line != null);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "检查组件更改",
            Content = new ScrollViewer
            {
                MaxHeight = 300,
                Content = new TextBlock { Text = string.Join("\n", lines), TextWrapping = TextWrapping.Wrap }
            },
            PrimaryButtonText = "应用",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
