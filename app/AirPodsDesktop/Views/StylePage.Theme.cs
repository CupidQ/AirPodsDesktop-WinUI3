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
}
