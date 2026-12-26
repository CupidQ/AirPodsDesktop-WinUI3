using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class ComponentsPage
{
    private readonly ModuleHistory _history = new();
    private bool _applying;
    private async void Apply(IEnumerable<string> disabled, bool batch = true, ModuleHistory.Operation operation = ModuleHistory.Operation.Change)
    {
        if (_applying) return;
        _applying = true;
        try
        {
            var previous = App.Options.DisabledModules;
            var next = disabled.Distinct().Order(StringComparer.Ordinal).ToArray();
            if (next.ToHashSet().SetEquals(previous))
            {
                Feedback.Severity = InfoBarSeverity.Informational;
                Feedback.Message = "当前配置已符合选择。";
                Feedback.IsOpen = true;
                return;
            }
            var warnings = Warnings(previous, next);
            if ((batch || warnings.Count > 0) && !await Confirm(previous, next, warnings)) return;
            if (!IsLoaded || !previous.SequenceEqual(App.Options.DisabledModules)) return;
            App.SaveOptions(App.Options with { DisabledModules = next });
            _history.Saved(previous, operation);
            Redo.IsEnabled = _history.Redo != null;
            Undo.IsEnabled = _history.Undo != null;
            int hidden = Catalog.Modules.Where(m => !m.Enabled).Sum(m => m.Pins);
            Feedback.Severity = InfoBarSeverity.Success;
            Feedback.Message = hidden == 0 ? "组件选择已保存。" : $"已保存，{hidden} 项收藏暂时隐藏。";
            Feedback.IsOpen = true;
        }
        catch (Exception ex)
        {
            Feedback.Severity = InfoBarSeverity.Error;
            Feedback.Message = ex.Message;
            Feedback.IsOpen = true;
        }
        finally
        {
            _applying = false;
            DispatcherQueue.TryEnqueue(() => { if (IsLoaded) Render(); });
        }
    }

    private async Task<bool> Confirm(string[] previous, string[] next, List<string> warnings)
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
                Content = new TextBlock { Text = string.Join("\n", warnings.Concat(lines)), TextWrapping = TextWrapping.Wrap }
            },
            PrimaryButtonText = "应用",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private static List<string> Warnings(string[] previous, string[] next)
    {
        bool Stopping(string id) => ModulePolicy.Active(id, previous) && !ModulePolicy.Active(id, next);
        var warnings = new List<string>();
        if (Stopping("focus") && App.Timer.Active)
            warnings.Add("正在运行的专注计时将结束，撤销设置无法恢复进度。");
        if (Stopping("journal"))
            warnings.Add("本次专注回顾和主题将清空，撤销设置无法恢复这些记录。");
        if (Stopping("commands"))
            warnings.Add("最近使用的命令将清空。");
        var hidden = Catalog.Modules.Where(m => Stopping(m.Id)).Sum(m => m.Pins);
        if (hidden > 0) warnings.Add($"将暂时隐藏 {hidden} 项收藏，启用后自动恢复。");
        return warnings;
    }
}
