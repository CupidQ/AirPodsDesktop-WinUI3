using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage : Page
{
    private StackPanel _panel = null!;
    public StylePage()
    {
        InitializeComponent();
        var search = new Microsoft.UI.Xaml.Input.KeyboardAccelerator
        {
            Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control
        };
        search.Invoked += (_, e) =>
        {
            e.Handled = true;
            FindOption.Focus(FocusState.Keyboard);
            FindOption.SelectAll();
        };
        KeyboardAccelerators.Add(search);
        LoadProfiles();
        ShowSettingsStatus();
        Loaded += (_, _) => Build();
    }

    private void Build()
    {
        Sections.Children.Clear();
        var p = App.Options;
        ShowMotionStatus();
        MotionControls.Children.Clear();
        var terms = FindOption.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matches = StyleOption.All.Where(o => o.Matches(terms) &&
            (ModifiedOnly.IsChecked != true || o.Modified(p))).ToArray();
        MatchCount.Text = matches.Length == 0 ? "没有匹配项" : $"{matches.Length} 项设置";
        bool filtering = terms.Length != 0 || ModifiedOnly.IsChecked == true;
        ResetSearch.Visibility = filtering ? Visibility.Visible : Visibility.Collapsed;
        Recovery.Visibility = !filtering || App.Preferences.Status != PreferenceStore.State.Ready ? Visibility.Visible : Visibility.Collapsed;
        Presets.Visibility = !filtering && Studio.Catalog.Enabled("profiles") ? Visibility.Visible : Visibility.Collapsed;
        MotionDemo.Visibility = matches.Any(o => o.Section == "动画") ? Visibility.Visible : Visibility.Collapsed;
        if (filtering) MotionDemo.IsExpanded = MotionDemo.Visibility == Visibility.Visible;
        foreach (var group in matches.GroupBy(o => o.Section))
        {
            if (group.Key == "动画") _panel = MotionControls;
            else Group(group.Key);
            foreach (var option in group)
            {
                if (option.Choices != null)
                    Choice(option.Title, option.Choices, option.Read(p), value => option.Change(App.Options, value));
                else Switch(option.Title, option.Read(p) == 1, value => option.Change(App.Options, value ? 1 : 0));
            }
        }
    }

    private void Group(string heading)
    {
        _panel = new StackPanel { Spacing = 14 };
        _panel.Children.Add(new TextBlock { Text = heading, FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        Sections.Children.Add(new Border { Style = (Style)Application.Current.Resources["SurfaceStyle"], Child = _panel });
    }

    private void Choice(string title, string[] values, int selected, Func<int, DesktopPreferences> change)
    {
        var box = new ComboBox
        {
            Header = title, ItemsSource = values, SelectedIndex = Math.Clamp(selected, 0, values.Length-1),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) Save(change(box.SelectedIndex)); };
        _panel.Children.Add(box);
    }

    private void Switch(string title, bool enabled, Func<bool, DesktopPreferences> change)
    {
        var toggle = new ToggleSwitch { Header = title, IsOn = enabled, OnContent = "开启", OffContent = "关闭" };
        toggle.Toggled += (_, _) => Save(change(toggle.IsOn));
        _panel.Children.Add(toggle);
    }

    private void Save(DesktopPreferences options)
    {
        try { App.SaveOptions(options); Problem.IsOpen = false; PreviewLayout(); ShowMotionStatus(); }
        catch (Exception ex)
        {
            Problem.Message = ex.Message;
            Problem.IsOpen = true;
            ShowSettingsStatus();
            Build();
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs args)
    {
        ResetFlyout.Hide();
        var defaults = new DesktopPreferences();
        Save(App.Options with
        {
            Material = defaults.Material,
            Navigation = defaults.Navigation,
            PaneSize = defaults.PaneSize,
            Motion = defaults.Motion,
            StartPage = defaults.StartPage,
            WindowSize = defaults.WindowSize,
            Width = defaults.Width,
            Height = defaults.Height,
            DefaultPin = defaults.DefaultPin,
            BarDensity = defaults.BarDensity,
            HideTracks = defaults.HideTracks,
            HideScan = defaults.HideScan,
            StripDetail = defaults.StripDetail,
            MiniSize = defaults.MiniSize,
            DeviceDensity = defaults.DeviceDensity,
            NoArt = defaults.NoArt,
            NoSignal = defaults.NoSignal,
            LargeNumbers = defaults.LargeNumbers,
            InvertEars = defaults.InvertEars,
            VerticalTiles = defaults.VerticalTiles,
            NoImbalance = defaults.NoImbalance,
        });
        Build();
    }

    private void FindOption_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded) Build();
    }

    private void ChangeFilter_Click(object sender, RoutedEventArgs args) => Build();

    private void ResetSearch_Click(object sender, RoutedEventArgs args)
    {
        ModifiedOnly.IsChecked = false;
        FindOption.Text = "";
        Build();
        FindOption.Focus(FocusState.Keyboard);
    }
}
