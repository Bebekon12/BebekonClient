using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Bebekon.App;

/// <summary>Retained WPF drawing. Only the small articulated transforms get clocks.</summary>
public sealed class SnowRunner : FrameworkElement
{
    private readonly TranslateTransform bounce = new();
    private readonly RotateTransform scarf = new(0, 558, 468);
    private readonly RotateTransform head = new(0, 745, 548);
    private readonly RotateTransform nearArm = new(0, 578, 588);
    private readonly RotateTransform farArm = new(0, 852, 608);
    private readonly RotateTransform nearLeg = new(0, 747, 822);
    private readonly RotateTransform farLeg = new(0, 609, 818);
    private readonly RotateTransform nearBoot = new(0, 747, 1018);
    private readonly RotateTransform farBoot = new(0, 609, 1014);
    private readonly ScaleTransform shadow = new(1, 1, 680, 1160);
    private static readonly Geometry ScarfClip = Geometry.Parse("M0,130 L490,130 536,404 582,462 553,510 Q492,502 439,523 L0,516 Z");
    private static readonly Geometry HeadClip = Geometry.Parse("M548,30 H1160 V540 L967,576 Q997,623 926,674 Q806,733 658,608 Q623,550 542,513 L539,439 565,414 547,365 Z");
    private static readonly Brush Snow = Ball("#FFFFFF", "#ECF7FF", "#80BEFA");
    private static readonly Brush Shade = Ball("#F5FBFF", "#CDE9FF", "#509AE6");
    private static readonly Brush Coal = Ball("#6FD1FF", "#0A4081", "#061B3F");
    private static readonly Brush Ground = new SolidColorBrush(Color.FromArgb(95, 4, 10, 26));
    private bool running;
    internal bool IsRunning => running && nearLeg.HasAnimatedProperties;

    public SnowRunner()
    {
        IsHitTestVisible = false;
        Unloaded += (_, _) => SetRunning(false);
    }

    private static Brush Ball(string highlight, string mid, string rim)
    {
        var fill = new RadialGradientBrush { Center = new(.55, .4), GradientOrigin = new(.66, .22), RadiusX = .65, RadiusY = .67 };
        foreach (var (hex, at) in new[] { (highlight, 0d), (mid, .58), (rim, 1d) })
            fill.GradientStops.Add(new((Color)ColorConverter.ConvertFromString(hex), at));
        fill.Freeze();
        return fill;
    }

    internal void SetRunning(bool enabled)
    {
        if (running == enabled) return;
        running = enabled;
        void Cycle(Animatable joint, DependencyProperty axis, params double[] values)
        {
            if (!enabled) { joint.BeginAnimation(axis, null); return; }
            var motion = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(840), RepeatBehavior = RepeatBehavior.Forever
            };
            for (var i = 0; i <= values.Length; i++)
                motion.KeyFrames.Add(new LinearDoubleKeyFrame(values[i % values.Length], KeyTime.FromPercent((double)i / values.Length)));
            Timeline.SetDesiredFrameRate(motion, 24);
            joint.BeginAnimation(axis, motion);
        }
        Cycle(bounce, TranslateTransform.YProperty, -34, -9, 14, -18, -34, -9, 14, -18);
        Cycle(shadow, ScaleTransform.ScaleXProperty, .80, .91, 1, .9, .8, .91, 1, .9);
        Cycle(head, RotateTransform.AngleProperty, -3, -1, 3, 1, -3, -1, 3, 1);
        Cycle(scarf, RotateTransform.AngleProperty, -6, -2, 6, 2, -6, -2, 6, 2);
        Cycle(nearLeg, RotateTransform.AngleProperty, -48, -28, 1, 32, 58, 42, 4, -30);
        Cycle(farLeg, RotateTransform.AngleProperty, 58, 42, 4, -30, -48, -28, 1, 32);
        Cycle(nearBoot, RotateTransform.AngleProperty, 14, 14, -2, -12, -9, -15, -12, 4);
        Cycle(farBoot, RotateTransform.AngleProperty, -9, -15, -12, 4, 14, 14, -2, -12);
        Cycle(nearArm, RotateTransform.AngleProperty, 58, 42, 5, -34, -54, -32, 3, 38);
        Cycle(farArm, RotateTransform.AngleProperty, -54, -32, 3, 38, 58, 42, 5, -34);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var image = (ImageSource)FindResource("BrandImage");
        var size = Math.Min(ActualWidth, ActualHeight);
        var bounds = new Rect(0, 0, 1254, 1254);
        dc.PushTransform(new TranslateTransform((ActualWidth - size) / 2, (ActualHeight - size) / 2));
        dc.PushTransform(new ScaleTransform(size / 1254, size / 1254));
        dc.PushTransform(shadow);
        dc.DrawEllipse(Ground, null, new(680, 1160), 342, 39);
        dc.Pop();
        if (!running) dc.DrawImage(image, bounds);
        else
        {
            void Layer(Geometry clip, RotateTransform rotation)
            {
                dc.PushTransform(rotation);
                dc.PushClip(clip);
                dc.DrawImage(image, bounds);
                dc.Pop(); dc.Pop();
            }
            void Leg(double x, RotateTransform hip, RotateTransform foot, Brush brush)
            {
                dc.PushTransform(hip);
                dc.DrawRoundedRectangle(brush, null, new(x - 69, 807, 144, 224), 65, 65);
                dc.PushTransform(foot);
                dc.DrawEllipse(brush, null, new(x + 21, 1015), 138, 108);
                dc.Pop(); dc.Pop();
            }
            void Arm(double x, RotateTransform pivot, Brush brush)
            {
                dc.PushTransform(pivot);
                dc.DrawRoundedRectangle(brush, null, new(x - 81, 552, 155, 246), 76, 76);
                dc.DrawEllipse(brush, null, new(x + 54, 765), 94, 103);
                dc.Pop();
            }
            dc.PushTransform(bounce);
            Layer(ScarfClip, scarf);
            Arm(852, farArm, Shade);
            Leg(609, farLeg, farBoot, Shade);
            dc.DrawEllipse(Snow, null, new(707, 735), 236, 221);
            Leg(747, nearLeg, nearBoot, Snow);
            dc.DrawEllipse(Coal, null, new(831, 734), 36, 36);
            dc.DrawEllipse(Coal, null, new(800, 815), 32, 32);
            Arm(578, nearArm, Snow);
            Layer(HeadClip, head);
            dc.Pop();
        }
        dc.Pop(); dc.Pop();
    }
}
