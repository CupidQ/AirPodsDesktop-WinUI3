using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage : Page
{

    private bool _editingMotion;
    private StyleOption[] _motion = [];

    public StylePage()
    {
        InitializeComponent();
        MotionDemo.Expanding += (_, _) => LoadMotionEditors();
        MotionDemo.Collapsed += (_, _) => MotionControls.Children.Clear();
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
        DefaultAction.Visibility = filtering ? Visibility.Collapsed : Visibility.Visible;
        if (App.Preferences.Status != PreferenceStore.State.Ready) Recovery.StartBringIntoView();
        Recovery.Visibility = !filtering || App.Preferences.Status != PreferenceStore.State.Ready ? Visibility.Visible : Visibility.Collapsed;
        Presets.Visibility = !filtering && Studio.Catalog.Enabled("profiles") ? Visibility.Visible : Visibility.Collapsed;
        MotionDemo.Visibility = matches.Any(o => o.Section == "动画") ? Visibility.Visible : Visibility.Collapsed;
        _motion = matches.Where(o => o.Section == "动画").ToArray();
        if (!filtering && _editingMotion) MotionDemo.IsExpanded = false;
        if (filtering) MotionDemo.IsExpanded = MotionDemo.Visibility == Visibility.Visible;
        _editingMotion = filtering;
        foreach (var group in matches.GroupBy(o => o.Section))
        {
            var items = group.ToArray();
            if (group.Key == "动画")
            {
                if (MotionDemo.IsExpanded) LoadMotionEditors();
            }
            else Sections.Children.Add(MakeGroup(group.Key, items, filtering));
        }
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

    private void LoadMotionEditors()
    {
        if (MotionControls.Children.Count == 0) Fill(MotionControls, _motion);
    }
}
