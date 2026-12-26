using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI.ViewManagement;

namespace AirPodsDesktop.Services;

// Short one-shot composition animations. The final frame always matches XAML.
internal static partial class MotionFx
{
    private static UISettings? _system;
    private static AccessibilitySettings? _access;
    internal static bool HighContrast
    {
        get
        {
            try { return (_access ??= new AccessibilitySettings()).HighContrast; }
            catch (System.Runtime.InteropServices.COMException) { return true; }
        }
    }

    public static bool Enabled
    {
        get
        {
            if (!Studio.Catalog.Enabled("motion") || App.Options.Motion == 2 ||
                (App.Options.Travel == 2 && App.Options.FadeLevel == 2)) return false;
            try
            {
                return (_system ??= new UISettings()).AnimationsEnabled
                    && !HighContrast;
            }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }
    }

    internal static string Status
    {
        get
        {
            if (!Studio.Catalog.Enabled("motion")) return "动态反馈组件已关闭";
            if (App.Options.Motion == 2) return "应用已选择静态显示";
            try
            {
                if (HighContrast) return "高对比度模式已停用动效";
                if (!(_system ??= new UISettings()).AnimationsEnabled) return "Windows 已关闭动画";
                if (App.Options.Travel == 2 && App.Options.FadeLevel == 2) return "位移与淡入均已关闭";
                return App.Options.Travel == 2 ? "仅淡入" : "动画已开启";
            }
            catch (System.Runtime.InteropServices.COMException) { return "无法读取系统动效策略，保持静态"; }
        }
    }

    private static bool Ready(FrameworkElement target) =>
        target.IsLoaded && target.Visibility == Visibility.Visible && target.XamlRoot is { IsHostVisible: true } &&
        App.MainWindow?.AppWindow is { IsVisible: true } window &&
        window.Presenter is not Microsoft.UI.Windowing.OverlappedPresenter
            { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } && Enabled;

    private static CompositionEasingFunction Ease(Compositor c) => App.Options.Easing switch
    {
        1 => c.CreateCubicBezierEasingFunction(new Vector2(.34f, 0), new Vector2(.24f, 1)),
        2 => c.CreateLinearEasingFunction(),
        _ => c.CreateCubicBezierEasingFunction(new Vector2(.16f, .84f), new Vector2(.24f, 1f))
    };

    private static void Timing(KeyFrameAnimation animation, int duration, int delay)
    {
        var plan = new MotionPlan(App.Options);
        animation.Duration = plan.Duration(duration);
        animation.DelayTime = plan.Delay(delay);
        animation.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
        animation.StopBehavior = AnimationStopBehavior.SetToFinalValue;
    }

    public static void Arrive(FrameworkElement target, int delay = 0, float y = 10, float x = 0, float alpha = .3f)
    {
        if (!Ready(target)) return;
        StartEntry(target, delay, y, x, alpha);
    }

    private static void StartEntry(FrameworkElement target, int delay, float y, float x, float alpha)
    {
        float travel = new MotionPlan(App.Options).Travel;
        if (travel == 0f) { StartFade(target, alpha, delay); return; }
        x *= travel;
        y *= travel;
        ElementCompositionPreview.SetIsTranslationEnabled(target, true);
        var visual = ElementCompositionPreview.GetElementVisual(target);
        var c = visual.Compositor;
        var move = c.CreateVector3KeyFrameAnimation();
        move.InsertKeyFrame(0, new(x, y, 0));
        move.InsertKeyFrame(1, Vector3.Zero, Ease(c));
        Timing(move, 340, delay);
        Remember(target, Channel.Offset);
        visual.StopAnimation("Translation");
        visual.StartAnimation("Translation", move);
        StartFade(target, alpha, delay);
    }

    public static void Fade(FrameworkElement target, float from = .3f, int delay = 0)
    {
        if (Ready(target)) StartFade(target, from, delay);
    }

    internal static async Task CrossFadeAsync(FrameworkElement foreground, FrameworkElement backdrop,
        CancellationToken cancellation)
    {
        if (!Ready(foreground) || App.Options.FadeLevel == 2 || App.Options.StaticCover) return;
        var compositor = ElementCompositionPreview.GetElementVisual(foreground).Compositor;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        batch.Completed += (_, _) => done.TrySetResult();
        try
        {
            StartFade(foreground, 0, 0);
            if (Ready(backdrop)) StartFade(backdrop, .25f, 0);
        }
        finally { batch.End(); }
        // A hidden or discarded composition target may not signal completion.
        try { await done.Task.WaitAsync(TimeSpan.FromSeconds(1), cancellation); }
        catch (TimeoutException) { }
    }

    private static void StartFade(FrameworkElement target, float from, int delay)
    {
        float final = (float)target.Opacity;
        from = new MotionPlan(App.Options).Opacity(from, final);
        if (Math.Abs(from - final) < .001f) return;
        var visual = ElementCompositionPreview.GetElementVisual(target);
        var c = visual.Compositor;
        var fade = c.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, from);
        fade.InsertKeyFrame(1, (float)target.Opacity, Ease(c));
        Timing(fade, 220, delay);
        Remember(target, Channel.Opacity);
        visual.StopAnimation("Opacity");
        visual.StartAnimation("Opacity", fade);
    }

    public static void Pop(FrameworkElement target, float peak = 1.04f, int delay = 0)
    {
        peak = new MotionPlan(App.Options).Peak(peak);
        if (peak == 1) return;
        if (!Ready(target)) return;
        StartPulse(target, peak, delay, App.Options.Elastic);
    }

    private static void StartPulse(FrameworkElement target, float peak, int delay, bool elastic)
    {
        var visual = ElementCompositionPreview.GetElementVisual(target);
        Remember(target, Channel.Scale);
        visual.StopAnimation("Scale");
        visual.CenterPoint = new Vector3((float)target.ActualWidth / 2, (float)target.ActualHeight / 2, 0);
        var c = visual.Compositor;
        if (elastic && (delay == 0 || App.Options.NoDelay))
        {
            var spring = c.CreateSpringVector3Animation();
            var plan = new MotionPlan(App.Options);
            var momentum = plan.SpringVelocity(peak);
            spring.InitialValue = Vector3.One;
            spring.FinalValue = Vector3.One;
            spring.InitialVelocity = new Vector3(momentum, momentum, 0);
            spring.Period = plan.SpringPeriod;
            spring.DampingRatio = MotionPlan.Damping;
            visual.StartAnimation("Scale", spring);
            return;
        }
        var pop = c.CreateVector3KeyFrameAnimation();
        pop.InsertKeyFrame(0, Vector3.One);
        pop.InsertKeyFrame(.36f, new Vector3(peak, peak, 1), Ease(c));
        pop.InsertKeyFrame(1, Vector3.One, Ease(c));
        Timing(pop, 390, delay);
        visual.StartAnimation("Scale", pop);
    }

    private static long _lastPage;
    public static bool PageInMotion => Environment.TickCount64 - _lastPage < 140;
    public static void PageEntry(FrameworkElement target, bool back, bool preview = false)
    {
        if (!Ready(target)) return;
        var plan = new MotionPlan(App.Options);
        long now = Environment.TickCount64;
        bool rapid = !preview && now - _lastPage < 200;
        if (!preview) _lastPage = now;
        if (rapid)
        {
            var visual = ElementCompositionPreview.GetElementVisual(target);
            visual.StopAnimation("Translation");
            StartFade(target, .83f, 0);
            return;
        }
        var (x, y) = plan.PageEntry(back, target.FlowDirection == FlowDirection.RightToLeft);
        if (x == 0 && y == 0) StartFade(target, .45f, 0);
        else StartEntry(target, 0, y, x, .62f);
    }
}
