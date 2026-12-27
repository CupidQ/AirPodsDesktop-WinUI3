using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.System;

namespace AirPodsDesktop.Views;

public sealed partial class ControlPage
{

    private readonly Queue<string> _modeEvents = new();
    private static string ModeName(int? mode) => mode switch
    {
        1 => "关闭", 2 => "主动降噪", 3 => "通透模式", 4 => "自适应", _ => "等待耳机回传"
    };

    private void UpdateModeCard(ControlSnapshot? old, ControlSnapshot state)
    {
        var mode = state.Phase == "connected" ? state.ListeningMode : null;
        ModeTitle.Text = ModeName(mode);
        if (!ControlIntent.SameConnection(old, state)) ClearModes();
        if (mode.HasValue && (old?.ListeningMode != mode || !ControlIntent.SameConnection(old, state)))
        {
            if (_modeEvents.Count == 12) _modeEvents.Dequeue();
            _modeEvents.Enqueue($"{DateTime.Now:HH:mm:ss}   {ModeName(mode)}");
            RecentModes.Text = string.Join(Environment.NewLine, _modeEvents.Reverse());
            ClearHistory.IsEnabled = true;
            ModeHistory.Header = $"本页模式变化  ·  最近 {_modeEvents.Count} 条";
        }
        if (mode == null) ConfirmedAt.Text = "";
        else if (old?.ListeningMode != mode || !ControlIntent.SameConnection(old, state))
            ConfirmedAt.Text = $"本页于 {DateTime.Now:HH:mm:ss} 观察到此模式";
        if (state.Speaking != old?.Speaking && state.Speaking.HasValue)
        {
            MotionFx.Fade(SpeakingText);
            if (state.DuckEnabled) MotionFx.Arrive(DuckStatus, y: state.Speaking.Value ? 5 : -5);
        }
        if (mode is >= 1 and <= 4 && old?.ListeningMode != mode)
            MotionFx.Pop(Modes[mode.Value - 1], 1.045f);
        if (old == null || old.ListeningMode != mode || state.Phase != old.Phase) DrawMode(mode);
        if (old?.ListeningMode != mode)
        {
            MotionFx.Pop(ModeLogo, 1.09f);
            MotionFx.Arrive(ModeTitle, y: 7);
            MotionFx.Arrive(ModeHint, delay: 42, y: 5);
        }
        ModeHint.Text = mode switch
        {
            1 => "不使用主动降噪或通透处理。",
            2 => "减少周围环境噪声，留意道路和安全提示。",
            3 => "让你更容易听见周围环境声。",
            4 => "由耳机根据环境改变噪声控制。",
            _ => "通道已连接，正在等待耳机回传设置。"
        };
        ModeIcon.Glyph = mode switch
        {
            1 => "\uE711", 2 => "\uE7F6", 3 => "\uE767", 4 => "\uE945", _ => "\uE9CE"
        };
    }

    private void Mode_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (sender is not ToggleButton origin || e.KeyStatus.IsMenuKeyDown || _busy) return;
        e.Handled = MoveModeFocus(origin, e.Key);
    }

    private bool MoveModeFocus(ToggleButton origin, VirtualKey key)
    {
        var modes = Modes;
        int index = Array.IndexOf(modes, origin);
        int columns = Grid.GetColumnSpan(origin) == 2 ? 2 : 4;
        int next = key switch
        {
            VirtualKey.Left when index % columns != 0 => index - 1,
            VirtualKey.Right when index % columns != columns - 1 => index + 1,
            VirtualKey.Up => index - columns,
            VirtualKey.Down => index + columns,
            VirtualKey.Home => Array.FindIndex(modes, m => m.IsEnabled),
            VirtualKey.End => Array.FindLastIndex(modes, m => m.IsEnabled),
            _ => -1
        };
        return next >= 0 && next < modes.Length && modes[next].IsEnabled && modes[next].Focus(FocusState.Keyboard);
    }

    private void Scenes_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool stacked = e.NewSize.Width < 432;
        Grid.SetColumn(TalkScene, stacked ? 0 : 1);
        Grid.SetRow(TalkScene, stacked ? 1 : 0);
        Grid.SetColumnSpan(FocusScene, stacked ? 2 : 1);
        Grid.SetColumnSpan(TalkScene, stacked ? 2 : 1);
    }

    private void ModeFeedback_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool stack = e.NewSize.Width < 384;
        Grid.SetRow(RestoreMode, stack ? 1 : 0);
        Grid.SetColumn(RestoreMode, stack ? 0 : 1);
        Grid.SetColumnSpan(ActionText, stack ? 2 : 1);
        Grid.SetColumnSpan(RestoreMode, stack ? 2 : 1);
    }

    private void ModeCard_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 400;
        ModeLogo.Width = ModeLogo.Height = narrow ? 48 : 76;
        ModeLogo.CornerRadius = new(narrow ? 24 : 38);
        ModeIcon.FontSize = narrow ? 22 : 32;
        ModeLogo.Visibility = e.NewSize.Width < 290 ? Visibility.Collapsed : Visibility.Visible;
        ModeCard.Padding = new(narrow ? 12 : 20);
    }

    private void DrawMode(int? mode)
    {
        ModeVisual.Children.Clear();
        ModeVisual.Visibility = mode.HasValue && Studio.Catalog.Enabled("modeArt") ? Visibility.Visible : Visibility.Collapsed;
        if (ModeVisual.Visibility == Visibility.Collapsed) return;
        for (var index = 0; index < 19; index++)
        {
            var x = Math.Abs(index - 9);
            var level = mode switch
            {
                1 => 3,
                2 => 3 + Math.Pow(x / 9d, 2) * 20,
                3 => 5 + Math.Abs(Math.Sin(index * .71)) * 19,
                _ => 4 + (1 - x / 10d) * 20 * Math.Abs(Math.Cos(index * .65))
            };
            var bar = new Border
            {
                Width = 3, Height = level, CornerRadius = new CornerRadius(1.5),
                VerticalAlignment = VerticalAlignment.Center,
                Background = ModeIcon.Foreground
            };
            var delay = x * 16;
            bar.Loaded += (_, _) => MotionFx.Arrive(bar, delay, y: 4, alpha: .15f);
            ModeVisual.Children.Add(bar);
        }
        ToolTipService.SetToolTip(ModeVisual, "听音模式示意图，不读取真实声音");
    }

    private async void Pair_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:bluetooth")))
                DriverText.Text = "请从 Windows 设置打开蓝牙与设备。";
        }
        catch { DriverText.Text = "请从 Windows 设置打开蓝牙与设备。"; }
    }

    private void ClearModes_Click(object sender, RoutedEventArgs e) => ClearModes();
    private void ClearModes()
    {
        _modeEvents.Clear();
        ClearHistory.IsEnabled = false;
        ModeHistory.Header = "本页模式变化";
        RecentModes.Text = "暂无模式变化";
    }
}
