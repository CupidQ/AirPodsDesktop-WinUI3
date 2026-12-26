using AirPodsDesktop.Services;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace AirPodsDesktop;

public sealed partial class MainWindow
{
    private void ApplyMaterial()
    {
        var material = MotionFx.HighContrast ? 3 : App.Options.Material;
        if (_material == material) return;
        _material = material;
        try
        {
            SystemBackdrop = material switch
            {
                2 when DesktopAcrylicController.IsSupported() => new DesktopAcrylicBackdrop(),
                0 or 1 when MicaController.IsSupported() => new MicaBackdrop
                    { Kind = material == 1 ? MicaKind.BaseAlt : MicaKind.Base },
                _ => null
            };
        }
        catch (System.Runtime.InteropServices.COMException) { SystemBackdrop = null; }
        OpaqueSurface.Visibility = SystemBackdrop == null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AccessibilityChanged()
    {
        ApplyMaterial();
        UpdateTitleColors();
    }
}
