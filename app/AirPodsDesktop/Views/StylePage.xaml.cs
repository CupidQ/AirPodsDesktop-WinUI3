using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage : Page
{

    private bool _editingMotion;
    private bool _motionWasOpen;
    private StyleOption[] _motion = [];

    public StylePage()
    {
        InitializeComponent();
        CreateThemeChoices();
        ThemeActions.SizeChanged += (_, _) => UpdateThemeActionLayout();
        var escape = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.Escape };
        escape.Invoked += (_, e) =>
        {
            if (!_trial.Active || Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Count != 0) return;
            e.Handled = true;
            CompleteTheme(false);
        };
        KeyboardAccelerators.Add(escape);
        ActualThemeChanged += (_, _) => { if (IsLoaded) UpdateThemeChoices(); };
        TransferArea.Collapsed += (_, _) => IncludeName.IsChecked = false;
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
        Loaded += (_, _) =>
        {
            MotionFx.AvailabilityChanged += RefreshMotion;
            MotionFx.AvailabilityChanged += ThemePolicyChanged;
            App.Core.SettingsChanged += ThemeSettingsChanged;
            UpdateThemeChoices();
            Build();
            if (App.Preferences.Status != PreferenceStore.State.Ready) Recovery.IsExpanded = true;
        };
        Unloaded += (_, _) =>
        {
            MotionFx.AvailabilityChanged -= RefreshMotion;
            MotionFx.AvailabilityChanged -= ThemePolicyChanged;
            App.Core.SettingsChanged -= ThemeSettingsChanged;
            CompleteTheme(false);
        };
    }

    private void Build()
    {
        Sections.Children.Clear();
        var p = App.Options;
        ShowMotionStatus();
        ShowSummary();
        MotionControls.Children.Clear();
        var terms = FindOption.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matches = StyleOption.All.Where(o => o.Matches(terms) &&
            (ModifiedOnly.IsChecked != true || o.Modified(p))).ToArray();
        MatchCount.Text = matches.Length == 0 ? "没有匹配项" : $"{matches.Length} 项设置";
        SettingsHelp.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SettingsHelp.Text = terms.Length == 0 ? "所有外观选项均保持默认。" :
            "未找到设置。可尝试“云母”“动画”或“播放栏”。设备相关设置在“电量与偏好”中。";
        bool filtering = terms.Length != 0 || ModifiedOnly.IsChecked == true;
        if (filtering && _trial.Active) CompleteTheme(false);
        var matchingTheme = terms.Length > 0 && terms.All(term =>
            "主题 浅色 深色 跟随系统 外观 日间 夜间".Contains(term, StringComparison.OrdinalIgnoreCase));
        bool showTheme = !filtering || matchingTheme && ModifiedOnly.IsChecked != true;
        ThemeChoices.Visibility = showTheme ? Visibility.Visible : Visibility.Collapsed;
        if (matchingTheme && showTheme && matches.Length == 0)
        {
            MatchCount.Text = "窗口主题";
            SettingsHelp.Visibility = Visibility.Collapsed;
        }
        ResetSearch.Visibility = filtering ? Visibility.Visible : Visibility.Collapsed;
        DefaultAction.Visibility = filtering ? Visibility.Collapsed : Visibility.Visible;
        if (!filtering && App.Preferences.Status != PreferenceStore.State.Ready)
            DispatcherQueue.TryEnqueue(() => { if (IsLoaded) Recovery.StartBringIntoView(); });
        Recovery.Visibility = !filtering || App.Preferences.Status != PreferenceStore.State.Ready ? Visibility.Visible : Visibility.Collapsed;
        Presets.Visibility = !filtering && Studio.Catalog.Enabled("profiles") ? Visibility.Visible : Visibility.Collapsed;
        MotionDemo.Visibility = matches.Any(o => o.Section == "动画") ? Visibility.Visible : Visibility.Collapsed;
        _motion = matches.Where(o => o.Section == "动画").ToArray();
        if (filtering && !_editingMotion) _motionWasOpen = MotionDemo.IsExpanded;
        if (!filtering && _editingMotion) MotionDemo.IsExpanded = _motionWasOpen;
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

    private DesktopPreferences? _beforeEdit;
    private bool _redo;

    private void Save(DesktopPreferences options)
    {
        try
        {
            var before = App.Options;
            StyleNotice.Visibility = Visibility.Collapsed;
            App.SaveOptions(options);
            if (StyleOption.All.Any(o => !o.Private && o.Read(before) != o.Read(options)) ||
                before.Width != options.Width || before.Height != options.Height)
            {
                _redo = false;
                _beforeEdit = before;
                RevertProfile.Visibility = Revert.Visibility = Visibility.Visible;
                RevertProfile.Content = Revert.Content = "撤销外观调整";
            }
            Problem.IsOpen = false;
            PreviewLayout();
            ShowMotionStatus();
            ShowSummary();
        }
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
        Save(StyleOption.Restore(App.Options, new()) with { Width = 0, Height = 0 });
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

    private void Revert_Click(object sender, RoutedEventArgs e)
    {
        if (_beforeEdit is not { } before) return;
        bool redo = _redo;
        Save(StyleOption.Restore(App.Options, before) with { Width = before.Width, Height = before.Height });
        if (Problem.IsOpen) return;
        _redo = !redo;
        RevertProfile.Content = Revert.Content = redo ? "撤销外观调整" : "重做外观调整";
        Build();
    }

    private void ShowSummary()
    {
        string Value(string key) => StyleOption.All.First(o => o.Key == key).Label(App.Options);
        LayoutSummary.Text = $"{Value(nameof(DesktopPreferences.Material))}  ·  {Value(nameof(DesktopPreferences.Navigation))}";
        EffectSummary.Text = $"{MotionStatus.Text}  ·  {StyleOption.All.Count(o => o.Modified(App.Options))} 项个性化选择";
    }
}
