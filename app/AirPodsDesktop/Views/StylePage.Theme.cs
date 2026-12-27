using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class StylePage
{

    private readonly ThemeTrial _trial = new();
    private readonly List<(Button Button, Border Indicator)> _themes = [];

    private void CreateThemeChoices()
    {
        ThemeRow.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 318;
            for (int i = 0; i < _themes.Count; ++i)
            {
                var option = _themes[i].Button;
                Grid.SetColumn(option, narrow ? 0 : i);
                Grid.SetColumnSpan(option, narrow ? 3 : 1);
                Grid.SetRow(option, narrow ? i : 0);
                ((StackPanel)option.Content).Orientation = narrow ? Orientation.Horizontal : Orientation.Vertical;
            }
        };
        foreach (var (value, title, icon) in new[]
        {
            ("system", "跟随系统", "\uE770"), ("light", "浅色", "\uE706"), ("dark", "深色", "\uE708")
        })
        {
            var label = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center };
            var mark = new Border { Height = 3, Width = 24, CornerRadius = new CornerRadius(2),
                Style = (Style)Application.Current.Resources["ThemeMarkStyle"] };
            var button = new Button
            {
                Tag = value, HorizontalAlignment = HorizontalAlignment.Stretch,
                Style = (Style)Application.Current.Resources["QuietButtonStyle"],
                Content = new StackPanel { Spacing = 6,
                    Children = { new FontIcon { Glyph = icon, FontSize = 20 }, label, mark } }
            };
            button.Click += PreviewTheme_Click;
            ToolTipService.SetToolTip(button, "试用" + title + "主题");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, title);
            Grid.SetColumn(button, _themes.Count);
            ThemeRow.Children.Add(button);
            _themes.Add((button, mark));
        }
    }

    private void UpdateThemeChoices()
    {
        string saved = App.Core.GetTheme();
        string selected = _trial.Pending ?? saved;
        foreach (var (button, indicator) in _themes)
        {
            button.IsEnabled = !MotionFx.HighContrast;
            bool current = (string)button.Tag == selected;
            indicator.Opacity = current ? 1 : 0;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(button,
                current ? _trial.Active ? "正在预览" : "当前主题" : "");
        }
        ThemeActions.Visibility = _trial.Active ? Visibility.Visible : Visibility.Collapsed;
        KeepTheme.IsEnabled = _trial.Active && !MotionFx.HighContrast;
        ThemeHint.Text = MotionFx.HighContrast ? "Windows 高对比度正在管理颜色。" : _trial.Active ? "仅预览。离开页面或按 Esc 可恢复原主题。" :
            selected == "system"
            ? ActualTheme == ElementTheme.Dark ? "跟随 Windows · 当前为深色" : "跟随 Windows · 当前为浅色"
            : "可试用其他主题，确认后才保存。";
    }

    private DispatcherTimer? _trialTimer;
    private void PreviewTheme_Click(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { Tag: string value } || !IsLoaded || MotionFx.HighContrast) return;
        if (!_trial.Preview(App.Core.GetTheme(), value, Environment.TickCount64)) return;
        App.ApplyTheme(value);
        UpdateThemeChoices();
        if (!_trial.Active) { _trialTimer?.Stop(); return; }
        if (_trialTimer == null)
        {
            _trialTimer = new() { Interval = TimeSpan.FromSeconds(1) };
            _trialTimer.Tick += (_, _) => TrialTick();
        }
        _trialTimer.Start();
        TrialTick();
        MotionFx.Arrive(ThemeActions, y: -6);
        if (sender is Button button) MotionFx.Pop(button, 1.035f);
    }

    private void TrialTick()
    {
        var seconds = _trial.Remaining(Environment.TickCount64);
        if (seconds == 0) { CompleteTheme(false); return; }
        TrialProgress.Value = seconds;
        KeepTheme.Content = $"保留 · {seconds} 秒";
    }

    internal void CancelThemePreview() => CompleteTheme(false);

    private void CompleteTheme(bool accept)
    {
        if (!_trial.Active) return;
        _trialTimer?.Stop();
        bool returnFocus = KeepTheme.FocusState == FocusState.Keyboard || RestoreTheme.FocusState == FocusState.Keyboard;
        var current = App.Core.GetTheme();
        var next = _trial.Finish(current, Environment.TickCount64, accept);
        try
        {
            if (next != null) App.Core.SetTheme(next);
            else App.ApplyTheme(current);
        }
        catch (IOException error)
        {
            App.ApplyTheme(current);
            Problem.Message = error.Message;
            Problem.IsOpen = true;
        }
        if (IsLoaded && returnFocus)
        {
            var selected = App.Core.GetTheme();
            var choice = _themes.FirstOrDefault(option => (string)option.Button.Tag == selected);
            choice.Button?.Focus(FocusState.Programmatic);
        }
        if (IsLoaded) UpdateThemeChoices();
    }

    private void KeepTheme_Click(object sender, RoutedEventArgs e) => CompleteTheme(true);
    private void RestoreTheme_Click(object sender, RoutedEventArgs e) => CompleteTheme(false);

    private void ThemePolicyChanged()
    {
        if (MotionFx.HighContrast) CompleteTheme(false);
        UpdateThemeChoices();
    }

    private void ThemeSettingsChanged(object? sender, AppSettings settings)
    {
        if (_trial.IsOutdated(App.Core.GetTheme())) CompleteTheme(false);
        UpdateThemeChoices();
    }

    private void UpdateThemeActionLayout()
    {
        bool narrow = ThemeActions.ActualWidth < 296;
        Grid.SetColumnSpan(KeepTheme, narrow ? 2 : 1);
        Grid.SetRow(RestoreTheme, narrow ? 1 : 0);
        Grid.SetColumn(RestoreTheme, narrow ? 0 : 1);
        Grid.SetColumnSpan(RestoreTheme, narrow ? 2 : 1);
    }
}
