using System.Numerics;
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
}
