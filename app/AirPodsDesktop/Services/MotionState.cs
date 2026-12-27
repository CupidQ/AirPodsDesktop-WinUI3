using System.Numerics;
using Microsoft.UI.Dispatching;
using Windows.UI.ViewManagement;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace AirPodsDesktop.Services;

internal static partial class MotionFx
{
    [Flags]
    private enum Channel { Offset = 1, Opacity = 2, Scale = 4 }

    private sealed class Running(FrameworkElement element)
    {
        public WeakReference<FrameworkElement> Target { get; } = new(element);
        public Channel Channels { get; set; }
        public long Since { get; set; }
    }

    private static readonly List<Running> Active = [];

    // UI thread only. Weak references keep navigated pages collectible.
    private static void Remember(FrameworkElement target, Channel channel)
    {
        long now = Environment.TickCount64;
        Running? entry = null;
        for (int i = Active.Count - 1; i >= 0; i--)
        {
            var item = Active[i];
            if (!item.Target.TryGetTarget(out var element) || now - item.Since > 1500) Active.RemoveAt(i);
            else if (element == target) entry = item;
        }
        if (entry == null)
        {
            entry = new Running(target);
            Active.Add(entry);
        }
        entry.Channels |= channel;
        entry.Since = now;
    }

    internal static void Finish()
    {
        foreach (var entry in Active)
        {
            if (!entry.Target.TryGetTarget(out var target) || !target.IsLoaded) continue;
            var visual = ElementCompositionPreview.GetElementVisual(target);
            if ((entry.Channels & Channel.Offset) != 0) visual.StopAnimation("Translation");
            if ((entry.Channels & Channel.Opacity) != 0)
            {
                visual.StopAnimation("Opacity");
                visual.Opacity = (float)target.Opacity;
            }
            if ((entry.Channels & Channel.Scale) != 0)
            {
                visual.StopAnimation("Scale");
                visual.Scale = Vector3.One;
            }
        }
        Active.Clear();
    }

    private static DispatcherQueue? _dispatcher;
    private static bool _watchMotion;
    private static bool _watchContrast;
    public static event Action? AvailabilityChanged;

    internal static void Connect(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        try
        {
            _access ??= new AccessibilitySettings();
            _access.HighContrastChanged += ContrastChanged;
            _watchContrast = true;
            _system ??= new UISettings();
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) &&
                Windows.Foundation.Metadata.ApiInformation.IsEventPresent(
                    "Windows.UI.ViewManagement.UISettings", "AnimationsEnabledChanged"))
            {
                _system.AnimationsEnabledChanged += MotionChanged;
                _watchMotion = true;
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException)
        {
            // On older versions each animation still reads the current OS policy.
        }
    }

    internal static void Disconnect()
    {
        _dispatcher = null;
        if (_watchMotion && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            _system!.AnimationsEnabledChanged -= MotionChanged;
        if (_watchContrast) _access!.HighContrastChanged -= ContrastChanged;
        _watchMotion = _watchContrast = false;
        Active.Clear();
    }

    private static void MotionChanged(UISettings sender, UISettingsAnimationsEnabledChangedEventArgs e) => Refresh();
    private static void ContrastChanged(AccessibilitySettings sender, object e) => Refresh();

    private static void Refresh() => _dispatcher?.TryEnqueue(() =>
    {
        if (_dispatcher == null) return;
        if (!Enabled) Finish();
        AvailabilityChanged?.Invoke();
    });
}
