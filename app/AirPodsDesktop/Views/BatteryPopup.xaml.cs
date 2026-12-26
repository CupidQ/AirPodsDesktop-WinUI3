using AirPodsDesktop.Services;
using Microsoft.UI.Xaml.Controls;

namespace AirPodsDesktop.Views;

public sealed partial class BatteryPopup : ContentDialog
{
    public BatteryPopup()
    {
        InitializeComponent();
        Opened += (_, _) =>
        {
            App.Core.StateUpdated += Render;
            App.Core.Lost += OnLost;
            Render(this, App.Core.GetState());
        };
        Closed += (_, _) =>
        {
            App.Core.StateUpdated -= Render;
            App.Core.Lost -= OnLost;
        };
    }

    private void OnLost(object? sender, EventArgs args) => Render(sender, null);
    private void Render(object? sender, DeviceInfo? info)
    {
        Title = info?.ModelName ?? "等待设备";
        PopupLeft.Text = $"左耳 {info?.Left.Display ?? "—"}";
        PopupRight.Text = $"右耳 {info?.Right.Display ?? "—"}";
        PopupCase.Text = $"充电盒 {info?.Case.Display ?? "—"}";
        PopupLeftBar.Value = Math.Max(0, info?.Left.Percent ?? 0);
        PopupRightBar.Value = Math.Max(0, info?.Right.Percent ?? 0);
        PopupCaseBar.Value = Math.Max(0, info?.Case.Percent ?? 0);
    }
}
