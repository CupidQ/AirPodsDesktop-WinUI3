using AirPodsDesktop.Studio;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StudioPage : Page
{
    internal static string? Requested;
    private int _revision;

    public StudioPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Section.ItemsSource = new[] { "所有类别" }.Concat(Catalog.Items.Select(i => i.Group).Distinct()).ToArray();
            Section.SelectedIndex = 0;
            Populate();
            OpenRequested();
        };
        Unloaded += (_, _) => _revision++;
    }

    private void Populate()
    {
        var tools = Catalog.Items.AsEnumerable();
        if (Section.SelectedIndex > 0) tools = tools.Where(t => t.Group == (string)Section.SelectedItem);
        foreach (var token in Keyword.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            tools = tools.Where(t => t.Key.Contains(token, StringComparison.OrdinalIgnoreCase) || t.Hint.Contains(token, StringComparison.OrdinalIgnoreCase));
        Library.ItemsSource = tools.ToArray();
        Library.SelectedIndex = Library.Items.Count == 0 ? -1 : 0;
        Describe();
    }

    private void Selected(object sender, SelectionChangedEventArgs args) => Describe();

    private void Describe()
    {
        _revision++;
        var item = Library.SelectedItem as Tool;
        Heading.Text = item?.Name ?? "未找到工具";
        Hint.Text = item?.Hint ?? "请尝试其他关键词。";
        Run.IsEnabled = item != null;
        Result.Text = "";
    }

    private async void Run_Click(object sender, RoutedEventArgs args)
    {
        if (Library.SelectedItem is not Tool item) return;
        int revision = ++_revision;
        Run.IsEnabled = false;
        try
        {
            var result = await item.Run();
            if (revision == _revision) Result.Text = result;
        }
        catch (Exception ex)
        {
            if (revision == _revision) Result.Text = $"操作未完成：{ex.Message}";
        }
        finally { if (revision == _revision) Run.IsEnabled = true; }
    }

    private void Keyword_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) Populate();
    }

    private void Section_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (IsLoaded) Populate();
    }

    internal void OpenRequested()
    {
        if (Requested is not { } key) return;
        Requested = null;
        Section.SelectedIndex = 0;
        Keyword.Text = "";
        Library.SelectedItem = Catalog.Items.FirstOrDefault(t => t.Key == key);
        if (Library.SelectedItem != null) Library.ScrollIntoView(Library.SelectedItem);
        Scroller.ChangeView(null, 0, null, true);
    }
}
