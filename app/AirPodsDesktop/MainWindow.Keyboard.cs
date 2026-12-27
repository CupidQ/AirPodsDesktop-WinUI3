using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private bool DialogOpen()
    {
        if (RootGrid.XamlRoot == null) return false;
        var popups = VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot);
        for (int i = 0; i < popups.Count; i++)
            if (popups[i].IsOpen && popups[i].Child is ContentDialog) return true;
        return false;
    }

    private readonly record struct ShortcutEntry(string Group, string Label, VirtualKey Key,
        VirtualKeyModifiers Modifiers = VirtualKeyModifiers.Control)
    {
        public string Gesture =>
            (Modifiers.HasFlag(VirtualKeyModifiers.Control) ? "Ctrl+" : "") +
            (Modifiers.HasFlag(VirtualKeyModifiers.Menu) ? "Alt+" : "") +
            (Modifiers.HasFlag(VirtualKeyModifiers.Shift) ? "Shift+" : "") +
            (Key switch
            {
                VirtualKey.Left => "←",
                VirtualKey.Right => "→",
                VirtualKey.Escape => "Esc",
                >= VirtualKey.Number0 and <= VirtualKey.Number9 => ((int)Key - (int)VirtualKey.Number0).ToString(),
                _ => Key.ToString()
            });
    }

    private readonly List<ShortcutEntry> _shortcuts = [];

    private void RegisterShortcuts()
    {
        const VirtualKeyModifiers plain = VirtualKeyModifiers.None;
        const VirtualKeyModifiers alt = VirtualKeyModifiers.Menu;
        const VirtualKeyModifiers ctrlShift = VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift;
        void Add(ShortcutEntry binding, Action action)
        {
            _shortcuts.Add(binding);
            var shortcut = new KeyboardAccelerator { Key = binding.Key, Modifiers = binding.Modifiers };
            shortcut.Invoked += (_, args) =>
            {
                if (_exiting || _helpOpen || _commandsOpen || !RootGrid.IsLoaded || DialogOpen()) return;
                if (binding.Key == VirtualKey.Escape && (!_restoreBounds.HasValue ||
                    VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot).Count != 0)) return;
                args.Handled = true;
                action();
            };
            RootGrid.KeyboardAccelerators.Add(shortcut);
        }

        Add(new("导航", "搜索功能", VirtualKey.K), FocusSearch);
        Add(new("导航", "快速命令", VirtualKey.P, ctrlShift), OpenCommands);
        Add(new("导航", "下一区域", VirtualKey.F6, plain), () => MoveRegion(false));
        Add(new("导航", "上一区域", VirtualKey.F6, VirtualKeyModifiers.Shift), () => MoveRegion(true));
        Add(new("导航", "返回", VirtualKey.Left, alt), () => Travel(true));
        Add(new("导航", "前进", VirtualKey.Right, alt), () => Travel(false));
        Add(new("导航", "键盘快捷键", VirtualKey.F1, plain), () => ShowHelp());

        Add(new("播放与设备", "开始或暂停扫描", VirtualKey.B), ToggleScanning);
        Add(new("播放与设备", "播放或暂停", VirtualKey.P), () => _ = App.Playback.SendAsync(Services.PlayerCommand.Toggle));
        Add(new("播放与设备", "正在播放", VirtualKey.I), () => NowPlaying_Click(this, new RoutedEventArgs()));
        Add(new("播放与设备", "本次隐藏所有曲目", VirtualKey.H, ctrlShift), HideMedia);
        Add(new("播放与设备", "系统音量", VirtualKey.V, alt | VirtualKeyModifiers.Control), OpenVolume);
        Add(new("播放与设备", "睡眠定时", VirtualKey.T, ctrlShift), OpenSleepEditor);

        Add(new("窗口", "隐藏到托盘", VirtualKey.H), HideToTray);
        Add(new("窗口", "切换迷你窗口", VirtualKey.M), ToggleMini);
        Add(new("窗口", "切换迷你视图", VirtualKey.M, ctrlShift), CycleMini);
        Add(new("窗口", "退出迷你窗口", VirtualKey.Escape, plain), ToggleMini);

        Add(new("页面", "我的设备", VirtualKey.Number1), () => SelectPage("Device"));
        Add(new("页面", "电量与偏好", VirtualKey.Number2), () => SelectPage("Battery"));
        Add(new("页面", "耳机控制", VirtualKey.Number3), () => SelectPage("Control"));
        Add(new("页面", "诊断日志", VirtualKey.Number4), () => SelectPage("Logs"));
        Add(new("页面", "本次使用", VirtualKey.Number5), () => SelectPage("History"));
        Add(new("页面", "工具库", VirtualKey.Number6), () => SelectPage("Studio"));
        Add(new("页面", "个性化", VirtualKey.Number7), () => SelectPage("Style"));
        Add(new("页面", "播放器", VirtualKey.Number8), () => SelectPage("Player"));
        Add(new("页面", "组件", VirtualKey.Number9), () => SelectPage("Components"));
        Add(new("页面", "专注聆听", VirtualKey.J), () => SelectPage("Focus"));
    }

    private IEnumerable<ShortcutEntry> HelpEntries()
    {
        foreach (var binding in _shortcuts) yield return binding;
        if (Studio.Catalog.Enabled("player"))
            yield return new("播放器内", "在当前位置添加书签", VirtualKey.D);
    }

    private StackPanel KeyboardHelp()
    {
        var panel = new StackPanel { Spacing = 10 };
        var contents = new StackPanel { Spacing = 8 };
        var scroller = new ScrollViewer
        {
            Content = contents, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            MaxHeight = Math.Clamp(RootGrid.ActualHeight - 314, 136, 410)
        };
        panel.Width = Math.Clamp(RootGrid.ActualWidth - 112, 210, 412);
        var query = new TextBox { PlaceholderText = "搜索操作或按键", MaxLength = 64 };
        query.Loaded += (_, _) => query.Focus(FocusState.Keyboard);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(query, "搜索键盘快捷键");
        var matches = new TextBlock { Style = (Style)Application.Current.Resources["SecondaryTextStyle"] };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(matches,
            Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var headers = new Dictionary<string, TextBlock>();
        var rows = new List<(ShortcutEntry Item, Grid View)>();
        panel.Children.Add(query);
        panel.Children.Add(matches);
        panel.Children.Add(scroller);
        string context = ContentFrame.Content switch
        {
            Views.ControlPage => "听音模式中用方向键预选，按空格或回车执行。",
            Views.PlayerPage => "在可定位的媒体中使用书签。曲目信息隐藏时不可添加。",
            _ => "用 F6 在导航、当前页面和播放栏间移动。"
        };
        panel.Children.Add(new TextBlock { Text = context,
            Style = (Style)Application.Current.Resources["SecondaryTextStyle"] });
        foreach (var group in HelpEntries().GroupBy(item => item.Group))
        {
            var heading = new TextBlock
            {
                Text = group.Key, FontSize = 17, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Margin = new(0, 8, 0, 2)
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(heading,
                Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            contents.Children.Add(heading);
            headers.Add(group.Key, heading);
            foreach (var item in group)
            {
                var row = new Grid { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new());
                row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
                var name = new TextBlock { Text = item.Label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                var keys = new Border
                {
                    Style = (Style)Application.Current.Resources["SurfaceStyle"], Padding = new(9, 4, 9, 4),
                    CornerRadius = new(7), Child = new TextBlock { Text = item.Gesture, FontSize = 13 }
                };
                Grid.SetColumn(keys, 1);
                row.Children.Add(name);
                row.Children.Add(keys);
                contents.Children.Add(row);
                rows.Add((item, row));
            }
        }
        void Filter()
        {
            string term = query.Text.Trim().Replace(" ", "");
            foreach (var header in headers.Values) header.Visibility = Visibility.Collapsed;
            int count = 0;
            foreach (var (item, view) in rows)
            {
                bool found = item.Gesture.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    item.Group.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    item.Label.Contains(term, StringComparison.OrdinalIgnoreCase);
                view.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
                if (!found) continue;
                headers[item.Group].Visibility = Visibility.Visible;
                count++;
            }
            matches.Text = count > 0 ? $"{count} 个快捷键" : "没有匹配项，试试 Ctrl 或页面名称。";
            scroller.ChangeView(null, 0, null, true);
        }
        query.TextChanged += (_, _) => Filter();
        Filter();
        return panel;
    }

    private bool _returnPageFocus;
    private void Travel(bool back)
    {
        if (back ? !ContentFrame.CanGoBack : !ContentFrame.CanGoForward) return;
        _returnPageFocus = true;
        try { if (back) GoBack(); else GoForward(); }
        finally { _returnPageFocus = false; }
    }

    private bool _focusSearch;
    private void CompleteSearchFocus()
    {
        if (!_focusSearch || _exiting || _restoreBounds.HasValue || DialogOpen()) return;
        if ((NavView.IsPaneOpen || NavView.PaneDisplayMode == NavigationViewPaneDisplayMode.Top) &&
            Search.Focus(FocusState.Keyboard)) _focusSearch = false;
    }

    private void ReturnToScanControl()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_exiting || _restoreBounds.HasValue || DialogOpen()) return;
            if (ScanToggle.Visibility != Visibility.Visible || !ScanToggle.Focus(FocusState.Keyboard))
                MoreButton.Focus(FocusState.Keyboard);
        });
    }

    private void FocusSearch()
    {
        if (_restoreBounds.HasValue) ToggleMini();
        _focusSearch = true;
        if (NavView.PaneDisplayMode != NavigationViewPaneDisplayMode.Top) NavView.IsPaneOpen = true;
        DispatcherQueue.TryEnqueue(CompleteSearchFocus);
    }

    private static bool Inside(DependencyObject? element, DependencyObject container)
    {
        for (var current = element; current != null; current = VisualTreeHelper.GetParent(current))
            if (ReferenceEquals(current, container)) return true;
        return false;
    }

    private WeakReference<FrameworkElement>? _lastContentFocus;

    private void MoveRegion(bool reverse)
    {
        if (RootGrid.XamlRoot == null) return;
        var popups = VisualTreeHelper.GetOpenPopupsForXamlRoot(RootGrid.XamlRoot);
        for (int i = 0; i < popups.Count; i++)
            if (popups[i].IsOpen && popups[i].Child is not ToolTip) return;
        var active = FocusManager.GetFocusedElement(RootGrid.XamlRoot) as DependencyObject;
        if (_restoreBounds.HasValue)
        {
            if (_miniMode == 1)
            {
                if (Inside(active, Transport)) MoreButton.Focus(FocusState.Keyboard);
                else Transport.Focus(FocusState.Keyboard);
            }
            else if (Inside(active, BottomBar)) FocusMiniMode();
            else if (!Transport.Focus(FocusState.Keyboard)) MoreButton.Focus(FocusState.Keyboard);
            return;
        }
        int current = Inside(active, BottomBar) ? 2 : Inside(active, ContentFrame) ? 1 : 0;
        if (current == 1 && active is FrameworkElement focus) _lastContentFocus = new(focus);
        int target = (current + (reverse ? 2 : 1)) % 3;
        if (target == 0) { FocusSearch(); return; }
        if (NavView.DisplayMode != NavigationViewDisplayMode.Expanded) NavView.IsPaneOpen = false;
        if (target == 1)
        {
            if (_lastContentFocus?.TryGetTarget(out var remembered) == true && remembered.IsLoaded &&
                Inside(remembered, ContentFrame) && remembered.Focus(FocusState.Keyboard)) return;
            if (FocusManager.FindFirstFocusableElement(ContentFrame) is UIElement first &&
                first.Focus(FocusState.Keyboard)) return;
        }
        if (!Transport.Focus(FocusState.Keyboard)) MoreButton.Focus(FocusState.Keyboard);
    }
}
