using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class ComponentsPage : Page
{
    public ComponentsPage()
    {
        InitializeComponent();
        var search = new Microsoft.UI.Xaml.Input.KeyboardAccelerator
        {
            Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control
        };
        search.Invoked += (_, e) =>
        {
            e.Handled = true;
            Find.Focus(FocusState.Keyboard);
            Find.SelectAll();
        };
        KeyboardAccelerators.Add(search);
        Loaded += (_, _) => Render();
    }

    private void Render()
    {
        Collection.Text = Catalog.NeedsSamples ? "分析组件共享一份采样，仅在本次使用记录开启时采集。" : "已暂停分析采样，保留已有记录。";
        int paused = Catalog.Modules.Count(m => m.Suspended);
        Scope.Text = paused == 0 ? "关闭组件会隐藏入口并停用相应任务。" :
            $"{paused} 个组件因依赖项暂停，启用所需组件后自动恢复。";
        Total.Text = $"已启用 {Catalog.Modules.Count(m => m.Enabled)} / {Catalog.Modules.Count}";
        ResetFilters.Visibility = Filtering ? Visibility.Visible : Visibility.Collapsed;
        Cards.Children.Clear();
        var modules = Catalog.Modules.AsEnumerable();
        var terms = Find.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        modules = modules.Where(m => terms.All(term => (m.Name + m.Detail + m.Category + ToolIndex.Aliases(m.Name)).Contains(term, StringComparison.OrdinalIgnoreCase)));
        modules = modules.Where(m => StateFilter.SelectedIndex switch { 1 => m.Enabled, 2 => !m.Enabled && !m.Suspended, 3 => m.Samples, 4 => m.Suspended, 5 => m.Pins > 0, 6 => !m.Enabled && m.Pins > 0, _ => true });
        var selected = modules.ToArray();
        if (selected.Length == 0) Cards.Children.Add(new TextBlock
        {
            Text = StateFilter.SelectedIndex == 6 ? "没有因停用而隐藏的收藏。" : "没有符合条件的组件。"
        });
        if (Filtering) Total.Text += $" · 找到 {selected.Length} 项";
        foreach (var group in selected.GroupBy(m => m.Category))
            Cards.Children.Add(CreateSection(group.Key, group.ToArray()));
        if (_focusId != null)
        {
            _focusId = null;
            StateFilter.Focus(FocusState.Keyboard);
        }
    }

    private string[]? _previous;
    private void Apply(IEnumerable<string> disabled)
    {
        try
        {
            var previous = App.Options.DisabledModules;
            App.SaveOptions(App.Options with { DisabledModules = disabled.Distinct().Order().ToArray() });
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
        DispatcherQueue.TryEnqueue(Render);
    }

    private void Find_Changed(object sender, TextChangedEventArgs e) { if (IsLoaded) Render(); }

    private void Filter_Changed(object sender, SelectionChangedEventArgs e) { if (IsLoaded) Render(); }

    private void SetModules(IEnumerable<Module> modules, bool enabled) =>
        Apply(ModulePolicy.ChangeGroup(App.Options.DisabledModules, modules.Select(m => m.Id), enabled));

    private void EnableAll_Click(object sender, RoutedEventArgs e) => SetModules(Catalog.Modules, true);

    private void PauseAnalysis_Click(object sender, RoutedEventArgs e) =>
        SetModules(Catalog.Modules.Where(m => m.Samples), false);

    private void Pinned_Click(object sender, RoutedEventArgs e)
    {
        var tools = Catalog.Modules.Where(m => m.Tools != null).ToArray();
        var disabled = ModulePolicy.ChangeGroup(App.Options.DisabledModules, tools.Select(m => m.Id), true);
        Apply(disabled.Concat(tools.Where(m => m.Pins == 0).Select(m => m.Id)));
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_previous != null) Apply(_previous);
    }

    private void CoreOnly_Click(object sender, RoutedEventArgs e) => SetModules(Catalog.Modules, false);

    private void ResetFilters_Click(object sender, RoutedEventArgs e)
    {
        Find.Text = "";
        StateFilter.SelectedIndex = 0;
        Find.Focus(FocusState.Keyboard);
    }

    private void PauseRecords_Click(object sender, RoutedEventArgs e) =>
        SetModules(Catalog.Modules.Where(m => m.Samples || m.Id is "shortsignal" or "duration" or "events" or "journal"), false);
}
