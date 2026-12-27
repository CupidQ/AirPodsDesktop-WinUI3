using AirPodsDesktop.Services;
using AirPodsDesktop.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private readonly List<string> _recentCommands = [];
    private bool _commandsOpen;

    private IEnumerable<QuickCommand> Commands()
    {
        foreach (var item in NavView.MenuItems.Concat(NavView.FooterMenuItems).OfType<NavigationViewItem>())
        {
            if (item.Tag is not string id || item.Visibility == Visibility.Collapsed) continue;
            var name = PageName(item);
            var aliases = id switch
            {
                "Player" => "播放器与临时书签 · media music podcast shuqian",
                "Device" => "我的设备与电量 · battery bluetooth dianliang",
                "Control" => "耳机控制 · ANC adaptive transparency 降噪 通透 自适应 jiangzao",
                "History" => "时间线和图表 · history trend jilu",
                "Battery" => "播放联动和提醒 · settings 入耳 开盖 自动暂停",
                "Logs" => "日志与诊断 · logs debug rizhi",
                "Focus" => "专注计时 · focus timer zhuanzhu",
                "Style" => "外观和动画 · theme motion donghua",
                "Components" => "组件管理 · modules zujian",
                _ => "查找工具 · tools studio"
            };
            yield return new("页面", name, aliases, () => SelectPage(id));
        }
        foreach (var tool in Studio.Catalog.Items)
        {
            yield return new("工具", tool.Key, tool.Hint + " " + Studio.ToolIndex.Aliases(tool.Group),
                () => OpenTool(new(Key: tool.Key)));
        }
        yield return new("设置", "摘戴与自动播放", "入耳检测 单耳 延迟 暂停", () => ShowPreferences(0));
        yield return new("设置", "低电量和补电目标", "充电盒 阈值 设备提醒", () => ShowPreferences(1));
        yield return new("设置", "免打扰排程", "工作日 夜间 静音", () => ShowPreferences(2));
        yield return new("设置", "检查设备设置", "修复 载入 只读 主题 锁定地址", ReviewDeviceFile);
        yield return new("设置", "启动和扫描范围", "过滤线 RSSI 登录 托盘", () => ShowPreferences(3));
        if (Studio.Catalog.Enabled("volume") && Studio.Catalog.Enabled("mixer"))
            yield return new("操作", "应用混音器", "按应用调整音量 · mixer session", () => OpenVolume(true));
        if (Studio.Catalog.Enabled("notices"))
        {
            yield return new("操作", "临时免打扰一小时", "提醒 静音 勿扰 quiet", () => MuteFor(60));
            if (App.Quiet.Muted(Environment.TickCount64))
                yield return new("操作", "取消临时免打扰", "恢复提醒 取消静音 quiet", () => MuteFor(0));
        }
        if (Studio.Catalog.Enabled("volume"))
            yield return new("操作", "系统音量", "输出、通话、静音 · volume mute", OpenVolume);
        yield return new("操作", "实时电量面板", "显示三路电量 · battery", ShowBatteryPopup);
        yield return new("操作", "迷你窗口", "打开或还原 · mini", ToggleMini);
        if (App.Media.Enabled)
        {
            if (App.Media.Shield)
                yield return new("操作", "结束本次曲目隐藏", "恢复媒体默认设置 · privacy", () => ApplyMediaVisibility(false));
            else yield return new("操作", "本次隐藏所有曲目", "分享屏幕 隐私 · Ctrl+Shift+H", HideMedia);
        }
        yield return new("操作", "睡眠定时", "定时停止播放，设置分钟数和播放源 · sleep timer", OpenSleepEditor);
        if (_sleep != null || _sleepPending)
            yield return new("操作", "取消定时暂停", "停止睡眠倒计时 · cancel sleep", () => _ = SetSleepAsync(0));
        yield return new("操作", "播放或暂停", "控制系统当前播放器 · play pause",
            () => _ = App.Playback.SendAsync(PlayerCommand.Toggle));
        yield return new("操作", "上一首", "控制系统当前播放器 · previous",
            () => _ = App.Playback.SendAsync(PlayerCommand.Previous));
        yield return new("操作", "下一首", "控制系统当前播放器 · next",
            () => _ = App.Playback.SendAsync(PlayerCommand.Next));
        if (_retry.Waiting)
            yield return new("操作", "取消自动重试", "暂停蓝牙重试计划", CancelRetry);
        yield return new("操作", App.Core.ScanAction, "切换 BLE 扫描状态 · scan", ToggleScanning);
        yield return new("操作", "复制设备摘要", "只复制型号和底栏摘要 · copy", () => Copy_Click(this, new RoutedEventArgs()));
        yield return new("操作", "清空最近命令", "立即清空本次运行的命令记录", () => _recentCommands.Clear());
    }

    private void Commands_Click(object sender, RoutedEventArgs e) => OpenCommands();

    private async void OpenCommands()
    {
        if (_commandsOpen || _helpOpen || DialogOpen() || _exiting) return;
        if (!Studio.Catalog.Enabled("commands")) { SelectPage("Components"); return; }
        _commandsOpen = true;
        try
        {
            var commands = Commands().OrderBy(c => _recentCommands.IndexOf(c.Key) is var index && index >= 0 ? index : 8).ToArray();
            var query = new TextBox { PlaceholderText = "查找功能   > 操作   # 工具", MaxLength = 80 };
            var list = new ListView { MaxHeight = 270, IsItemClickEnabled = true };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(list, "匹配的功能");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(query, "搜索命令");
            var body = new StackPanel { Spacing = 10 };
            var scope = new ComboBox
            {
                ItemsSource = new[] { "所有功能", "页面", "工具", "操作", "最近使用", "收藏工具" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(scope, "搜索范围");
            body.Children.Add(scope);
            body.Children.Add(query);
            body.Children.Add(list);
            var count = new TextBlock { FontSize = 12 };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(count, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            body.Children.Add(count);
            var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Style = (Style)Application.Current.Resources["SecondaryTextStyle"] };
            body.Children.Add(hint);
            list.SelectionChanged += (_, _) => hint.Text = (list.SelectedItem as QuickCommand)?.Help ?? "没有匹配的命令";
            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot, Title = "快速命令", RequestedTheme = RootGrid.ActualTheme,
                Content = body, PrimaryButtonText = "打开", CloseButtonText = "取消"
            };
            void Update()
            {
                var text = query.Text;
                var group = scope.SelectedItem as string;
                var source = text.StartsWith('>') ? commands.Where(c => c.Group == "操作") :
                    text.StartsWith('#') ? commands.Where(c => c.Group == "工具") :
                    scope.SelectedIndex switch
                    {
                        4 => commands.Where(c => _recentCommands.Contains(c.Key)),
                        5 => commands.Where(c => c.Group == "工具" && App.Options.PinnedTools.Contains(c.Name)),
                        <= 0 => commands.AsEnumerable(),
                        _ => commands.Where(c => c.Group == group)
                    };
                list.ItemsSource = QuickCommand.Match(source, text.TrimStart('>', '#')).ToArray();
                count.Text = $"{list.Items.Count} 项结果";
                list.SelectedIndex = list.Items.Count == 0 ? -1 : 0;
                dialog.IsPrimaryButtonEnabled = list.SelectedItem != null;
                if (list.Items.Count == 0) hint.Text = "没有找到，试试缩短关键词或选择所有功能。";
            }
            query.TextChanged += (_, _) => Update();
            scope.SelectionChanged += (_, _) => Update();
            QuickCommand? chosen = null;
            void Accept(QuickCommand command)
            {
                chosen = command;
                dialog.Hide();
            }
            query.KeyDown += (_, args) =>
            {
                if (list.Items.Count == 0) return;
                if (args.Key == VirtualKey.Enter && list.SelectedItem is QuickCommand command)
                {
                    args.Handled = true;
                    Accept(command);
                    return;
                }
                if (args.Key is VirtualKey.Down or VirtualKey.Up)
                {
                    args.Handled = true;
                    var delta = args.Key == VirtualKey.Down ? 1 : -1;
                    list.SelectedIndex = (list.SelectedIndex + delta + list.Items.Count) % list.Items.Count;
                    list.ScrollIntoView(list.SelectedItem);
                    return;
                }
            };
            list.ItemClick += (_, args) => { if (args.ClickedItem is QuickCommand command) Accept(command); };
            dialog.Opened += (_, _) =>
            {
                query.Focus(FocusState.Keyboard);
                MotionFx.Arrive(list, y: 6);
            };
            Update();
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary) chosen = list.SelectedItem as QuickCommand;
            if (chosen != null)
            {
                _recentCommands.Remove(chosen.Key);
                _recentCommands.Insert(0, chosen.Key);
                if (_recentCommands.Count > 8) _recentCommands.RemoveAt(8);
                DispatcherQueue.TryEnqueue(() => chosen.Invoke());
            }
        }
        catch (Exception error) { Serilog.Log.Warning(error, "Command dialog unavailable"); }
        finally { _commandsOpen = false; }
    }

    internal void ShowPreferences(int area)
    {
        SelectPage("Battery");
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ContentFrame.Content is BatteryPage page) page.SelectArea(area);
        });
    }

    internal void ShowCellTrend(Studio.MetricKind channel)
    {
        if (!Studio.Catalog.Enabled("trend")) return;
        SelectPage("History");
        DispatcherQueue.TryEnqueue(() =>
        {
            if (ContentFrame.Content is HistoryPage page) page.OpenBatteryTrend(channel);
        });
    }
}
