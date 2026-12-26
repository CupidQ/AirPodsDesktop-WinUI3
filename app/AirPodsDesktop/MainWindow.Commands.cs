using AirPodsDesktop.Services;
using AirPodsDesktop.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private bool _commandsOpen;

    private IEnumerable<QuickCommand> Commands()
    {
        foreach (var item in NavView.MenuItems.Concat(NavView.FooterMenuItems).OfType<NavigationViewItem>())
        {
            if (item.Tag is not string id || item.Visibility == Visibility.Collapsed) continue;
            var name = id == "Focus" ? "专注聆听" : item.Content?.ToString() ?? id;
            yield return new("页面", name, id, () => SelectPage(id));
        }
        foreach (var tool in Studio.Catalog.Items)
        {
            yield return new("工具", tool.Key, tool.Hint, () =>
            {
                StudioPage.Requested = tool.Key;
                if (ContentFrame.Content is StudioPage current) current.OpenRequested();
                SelectPage("Studio");
            });
        }
    }

    private void Commands_Click(object sender, RoutedEventArgs e) => OpenCommands();

    private async void OpenCommands()
    {
        if (_commandsOpen) return;
        if (!Studio.Catalog.Enabled("commands")) { SelectPage("Components"); return; }
        _commandsOpen = true;
        try
        {
            var commands = Commands().ToArray();
            var query = new TextBox { PlaceholderText = "查找功能", MaxLength = 80 };
            var list = new ListView { MaxHeight = 270, IsItemClickEnabled = true };
            var body = new StackPanel { Spacing = 10 };
            body.Children.Add(query);
            body.Children.Add(list);
            var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["SecondaryTextStyle"] };
            body.Children.Add(hint);
            list.SelectionChanged += (_, _) => hint.Text = (list.SelectedItem as QuickCommand)?.Help ?? "没有匹配的命令";
            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot, Title = "快速命令", RequestedTheme = RootGrid.ActualTheme,
                Content = body, PrimaryButtonText = "打开", CloseButtonText = "取消"
            };
            void Update()
            {
                list.ItemsSource = QuickCommand.Match(commands, query.Text).ToArray();
                list.SelectedIndex = list.Items.Count == 0 ? -1 : 0;
                dialog.IsPrimaryButtonEnabled = list.SelectedItem != null;
            }
            query.TextChanged += (_, _) => Update();
            dialog.Opened += (_, _) => query.Focus(FocusState.Keyboard);
            Update();
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && list.SelectedItem is QuickCommand selected)
                DispatcherQueue.TryEnqueue(() => selected.Invoke());
        }
        catch (Exception error) { Serilog.Log.Warning(error, "Command dialog unavailable"); }
        finally { _commandsOpen = false; }
    }
}
