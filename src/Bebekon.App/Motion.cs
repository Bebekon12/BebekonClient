using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Bebekon.App;
/// <summary>Short interaction animations. No idle timer, and reduced motion is respected.</summary>
public static class Motion
{
    private static readonly List<WeakReference<FrameworkElement>> Elements = [];
    public static bool Enabled => ThemeManager.Animations && SystemParameters.ClientAreaAnimation;
    // A non-interactive overlay fades independently of the hit area, text and focus ring.
    public static readonly DependencyProperty HighlightProperty = DependencyProperty.RegisterAttached(
        "Highlight", typeof(double), typeof(Motion), new PropertyMetadata(0d, HighlightChanged));
    public static void SetHighlight(DependencyObject obj, double value) => obj.SetValue(HighlightProperty, value);
    public static double GetHighlight(DependencyObject obj) => (double)obj.GetValue(HighlightProperty);
    private static void HighlightChanged(DependencyObject obj, DependencyPropertyChangedEventArgs args)
    {
        if (obj is not Border wash) return;
        var target = (double)args.NewValue;
        var from = wash.Opacity;
        var animate = Enabled && wash.IsVisible && wash.IsLoaded && Math.Abs(from - target) > .001;
        wash.BeginAnimation(UIElement.OpacityProperty, animate ? Tween(from, target, target == 0 ? 190 : 150) : null);
        wash.Opacity = target;
    }

    public static readonly DependencyProperty SwitchOnProperty = DependencyProperty.RegisterAttached(
        "SwitchOn", typeof(bool), typeof(Motion), new PropertyMetadata(false, (d, _) => Slide((Control)d, true)));
    public static void SetSwitchOn(DependencyObject obj, bool value) => obj.SetValue(SwitchOnProperty, value);
    public static bool GetSwitchOn(DependencyObject obj) => (bool)obj.GetValue(SwitchOnProperty);
    public static readonly DependencyProperty SlidingSwitchProperty = DependencyProperty.RegisterAttached("SlidingSwitch", typeof(bool), typeof(Motion), new PropertyMetadata(false, SwitchChanged));
    public static void SetSlidingSwitch(DependencyObject obj, bool value) => obj.SetValue(SlidingSwitchProperty, value);
    public static bool GetSlidingSwitch(DependencyObject obj) => (bool)obj.GetValue(SlidingSwitchProperty);
    public static readonly DependencyProperty SwitchOffsetProperty = DependencyProperty.RegisterAttached("SwitchOffset", typeof(double), typeof(Motion), new PropertyMetadata(0d, OffsetChanged));
    public static void SetSwitchOffset(DependencyObject obj, double value) => obj.SetValue(SwitchOffsetProperty, value);
    public static double GetSwitchOffset(DependencyObject obj) => (double)obj.GetValue(SwitchOffsetProperty);
    private static int nextCleanup = 500;
    private static void Track(FrameworkElement element)
    {
        if (Elements.Count >= nextCleanup)
        {
            Elements.RemoveAll(reference => !reference.TryGetTarget(out _));
            nextCleanup = Elements.Count + 500;
        }
        Elements.Add(new(element));
    }
    private static DoubleAnimation Tween(double from, double to, int duration) => new(from, to, TimeSpan.FromMilliseconds(duration)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop };
    private static void SwitchChanged(DependencyObject obj, DependencyPropertyChangedEventArgs args)
    {
        if (obj is not Control control) return;
        if ((bool)args.NewValue)
        {
            Track(control);
            control.Loaded += Sync;
            control.Unloaded += Sync;
        }
        else
        {
            control.Loaded -= Sync;
            control.Unloaded -= Sync;
            Slide(control, false);
        }
    }

    private static void Sync(object sender, RoutedEventArgs args) => Slide((Control)sender, false);
    private static void Slide(Control control, bool animate)
    {
        var target = GetSwitchOn(control) ? 20d : 0d;
        var from = GetSwitchOffset(control);
        var move = animate && control.IsLoaded && control.IsVisible && Enabled && from != target;
        control.BeginAnimation(SwitchOffsetProperty, move ? Tween(from, target, 195) : null);
        SetSwitchOffset(control, target);
        if (!move && control.IsLoaded) MoveThumb(control, target);
    }

    private static void OffsetChanged(DependencyObject obj, DependencyPropertyChangedEventArgs args)
    {
        if (obj is Control control && control.IsLoaded) MoveThumb(control, (double)args.NewValue);
    }
    private static void MoveThumb(Control control, double offset)
    {
        if (control.Template?.FindName("Thumb", control) is not FrameworkElement thumb) return;
        if (thumb.RenderTransform is not TranslateTransform { IsFrozen: false } slide)
            thumb.RenderTransform = slide = new TranslateTransform();
        slide.X = offset;
        if (control.Template.FindName("OnTrack", control) is Border track) track.Opacity = offset / 20;
    }
    internal static void ResetAll()
    {
        foreach (var reference in Elements)
            if (reference.TryGetTarget(out var element) && element is Control control) Slide(control, false);
    }
    internal static void Reveal(FrameworkElement element, int delay = 0)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        var transform = element.RenderTransform as TranslateTransform ?? new TranslateTransform(); element.RenderTransform = transform; transform.BeginAnimation(TranslateTransform.YProperty, null); transform.Y = 0;
        if (!Enabled || element.Visibility != Visibility.Visible) return;
        var opacity = Tween(.25, 1, 230); opacity.BeginTime = TimeSpan.FromMilliseconds(delay);
        var offset = Tween(10, 0, 250); offset.BeginTime = opacity.BeginTime;
        element.BeginAnimation(UIElement.OpacityProperty, opacity); transform.BeginAnimation(TranslateTransform.YProperty, offset);
    }
}
