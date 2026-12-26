using AirPodsDesktop.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryCell : UserControl
{
    public BatteryCell()
    {
        InitializeComponent();
        Unloaded += (_, _) => _details?.Hide();
    }

    private (bool Large, bool Native, bool Low, string? Rule) _appearance;
    private BatteryReading? _reading;

    internal void Clear()
    {
        _details?.Hide();
        _reading = null;
        NativeGauge.IsActive = false;
        NativeGauge.Visibility = Meter.Visibility = Bolt.Visibility = Visibility.Collapsed;
        Caption.Text = "—";
        StateText.Text = "";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Surface, "等待电量广播");
        ToolTipService.SetToolTip(Surface, null);
    }

    internal void Show(BatteryReading value, bool sameDevice)
    {
        var before = sameDevice ? _reading : null;
        _reading = value;
        if (!sameDevice) _details?.Hide();
        else if (_details != null) RefreshDetails(value);
        var appearance = (App.Options.LargeNumbers, App.Options.NativeMeter,
            value.Low(App.Options), Studio.Catalog.Enabled("notices") ? value.WarningRule(App.Options) : "通知组件已关闭");
        if (before == value && _appearance == appearance) return;
        bool meterChanged = _appearance.Native != appearance.NativeMeter;
        _appearance = appearance;
        Label.Text = value.Name;
        Caption.Text = value.Level;
        StateText.Text = value.State;
        Caption.FontSize = App.Options.LargeNumbers ? 26 : _compact ? 22 : 20;
        if (_compact) Gauge.Width = Gauge.Height = App.Options.LargeNumbers ? 80 : 72;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Surface, value.AccessibleLabel);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(Surface, "查看电量详情和提醒设置");
        ToolTipService.SetToolTip(Surface, value.AccessibleLabel + "\n" +
            _appearance.Rule);
        UpdateColors(value);
        if (before?.Charging != value.Charging) Charging(Bolt, value.Charging);
        if (meterChanged || before?.Percent != value.Percent || before?.Charging != value.Charging)
        {
            Track.Visibility = App.Options.NativeMeter && value.Known ? Visibility.Collapsed : Visibility.Visible;
            NativeGauge.IsActive = value.Known && App.Options.NativeMeter;
            NativeGauge.Value = value.Known ? value.Percent : 0;
            DrawMeter(Meter, NativeGauge, value.Percent, value.Name, value.Charging);
        }
        if (before is not { } old || (_compact && App.Options.StaticMini)) return;
        AnimateLevel(old.Percent, value.Percent, Caption, App.Options.NativeMeter ? NativeGauge : Meter);
        if (old.LidOpen != value.LidOpen && !App.Options.StaticBattery)
        {
            MotionFx.Arrive(StateText, y: value.LidOpen ? 6 : -6);
            MotionFx.Pop(this, value.LidOpen ? 1.035f : .976f);
        }
    }

    private static void AnimateLevel(int old, int next, TextBlock caption, FrameworkElement ring)
    {
        if (App.Options.StaticBattery) return;
        if (old == next) return;
        if (old >= 0 && next == 100) MotionFx.Pop(ring, 1.075f, 65);
        if (next < 0 || old < 0) { MotionFx.Fade(caption); return; }
        MotionFx.Arrive(caption, y: next > old ? 7 : -7);
    }

    private void Charging(Border bolt, bool on)
    {
        bolt.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on && !App.Options.StaticBattery && (!_compact || !App.Options.StaticMini)) MotionFx.Arrive(bolt, y: 7, alpha: 0);
    }

    private void DrawMeter(Ellipse meter, ProgressRing system, int percent, string label, bool charging)
    {
        var value = Math.Clamp(percent, 0, 100);
        if (App.Options.NativeMeter)
        {
            meter.Visibility = Visibility.Collapsed;
            system.Visibility = percent is >= 0 and <= 100 ? Visibility.Visible : Visibility.Collapsed;
            return;
        }
        system.Visibility = Visibility.Collapsed;
        meter.Visibility = percent is > 0 and <= 100 ? Visibility.Visible : Visibility.Collapsed;
        if (meter.Visibility == Visibility.Collapsed) return;
        if (charging && !App.Options.StaticBattery && (!_compact || !App.Options.StaticMini)) MotionFx.Fade(meter, .6f);
        const double circumference = Math.PI * 86 / 6;
        var length = circumference * value / 100d;
        // Round caps project half a stroke beyond each end of an open dash.
        meter.StrokeDashArray = value == 100 ? new DoubleCollection() :
            new DoubleCollection { Math.Max(.01, length - 1), circumference + 1 };
        meter.StrokeDashOffset = value == 100 ? 0 : -.5;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(meter, $"{label}电量 {value}%");
    }

    private string? _tone;
    private void UpdateColors(BatteryReading value)
    {
        var tone = value.Charging || value.Percent == 100 ? "Charging" : value.Low(App.Options) ? "Low" : "Standard";
        if (tone == _tone) return;
        _tone = tone;
        Meter.Style = (Style)Application.Current.Resources[tone + "Ellipse"];
        NativeGauge.Style = (Style)Application.Current.Resources[tone + "Gauge"];
    }

    private bool _compact;

    internal void UseCompactLayout(int index)
    {
        _compact = true;
        SetCompactOrder(index);
        Body.RowSpacing = 3;
        Surface.Padding = new Thickness(5, 7, 5, 7);
        Surface.CornerRadius = new CornerRadius(13);
        Surface.VerticalAlignment = VerticalAlignment.Stretch;
        Surface.VerticalContentAlignment = VerticalAlignment.Center;
        Label.FontSize = 13;
        StateText.MaxLines = 1;
        StateText.TextTrimming = TextTrimming.CharacterEllipsis;
        Gauge.Width = Gauge.Height = App.Options.LargeNumbers ? 80 : 72;
    }

    internal void ArrangeRow(bool row)
    {
        Body.ColumnSpacing = row ? 16 : 0;
        Gauge.Width = Gauge.Height = row ? App.Options.LargeNumbers ? 90 : 74 : 100;
        Body.RowSpacing = row ? 5 : 10;
        Grid.SetRow(Gauge, row ? 0 : 1);
        Grid.SetRowSpan(Gauge, row ? 2 : 1);
        Grid.SetColumn(Gauge, row ? 1 : 0);
        Grid.SetRow(StateText, row ? 1 : 2);
        Label.HorizontalAlignment = StateText.HorizontalAlignment = row ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        Label.VerticalAlignment = row ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        StateText.VerticalAlignment = row ? VerticalAlignment.Top : VerticalAlignment.Center;
    }



    internal void FitCompact(double width, double height)
    {
        if (!_compact || width <= 0 || height <= 0) return;
        double limit = App.Options.LargeNumbers ? 80 : 72;
        bool small = width < 320 || height < 166;
        StateText.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        double size = Math.Clamp(Math.Min((width - 90) / 3, height - (small ? 100 : 119)), 42, limit);
        Gauge.Width = Gauge.Height = Math.Floor(size);
        Caption.FontSize = App.Options.LargeNumbers || size < 65 ? 26 : 22;
    }

    internal void SetCompactOrder(int position)
    {
        if (_compact) Surface.TabIndex = position;
    }
}
