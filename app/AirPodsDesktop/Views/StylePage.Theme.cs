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
        foreach (var (value, title, icon) in new[]
        {
            ("system", "跟随系统", "\uE770"), ("light", "浅色", "\uE706"), ("dark", "深色", "\uE708")
        })
        {
            var label = new TextBlock { Text = title, HorizontalAlignment = HorizontalAlignment.Center };
            var mark = new Border { Height = 3, Width = 24, CornerRadius = new CornerRadius(2),
                Style = (Style)Application.Current.Resources["ThemeMarkStyle"] };
            var button = new Button
            {
                Tag = value, HorizontalAlignment = HorizontalAlignment.Stretch,
                Style = (Style)Application.Current.Resources["QuietButtonStyle"],
                Content = new StackPanel { Spacing = 6,
                    Children = { new FontIcon { Glyph = icon, FontSize = 20 }, label, mark } }
            };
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
            bool current = (string)button.Tag == selected;
            indicator.Opacity = current ? 1 : 0;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(button,
                current ? _trial.Active ? "正在预览" : "当前主题" : "");
        }
        ThemeHint.Text = _trial.Active ? "仅预览。离开页面或按 Esc 可恢复原主题。" :
            selected == "system"
            ? ActualTheme == ElementTheme.Dark ? "跟随 Windows · 当前为深色" : "跟随 Windows · 当前为浅色"
            : "可试用其他主题，确认后才保存。";
    }
}
