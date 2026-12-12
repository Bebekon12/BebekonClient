using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Bebekon.App;

/// <summary>One shared, pre-rendered run cycle. No timers or window-wide rendering callbacks.</summary>
public sealed class SnowRunner : FrameworkElement
{
    private const int FrameCount = 24;
    private const int CycleMs = 800;
    // At 150% display scaling this is one physical pixel per source pixel.
    // 24 transparent frames use about 5.4 MiB, shared by every visit to Home.
    private const int PixelWidth = 303;
    private const int PixelHeight = 195;
    private const double Ground = 1120;
    private const double Size = 1254;
    private const double Wake = 690;
    private static readonly Rect Sprite = new(0, 0, Size, Size);
    private static readonly Rect CanvasBounds = new(-Wake, 0, Size + Wake, Size);
    private const int Columns = 6;
    private const int Rows = FrameCount / Columns;
    private sealed record Cycle(BitmapSource Sheet, MatrixAnimationUsingKeyFrames Steps);
    private static readonly ConditionalWeakTable<ImageSource, Task<Cycle>> Cycles = new();
    private readonly MatrixTransform step = new();
    private Cycle? cycle;
    private bool requested, preparing;
    internal bool IsRunning => step.HasAnimatedProperties;
    internal Matrix CurrentPose => step.Matrix;

    private static readonly Geometry ScarfClip = Geometry.Parse("M0,130 L490,130 538,406 583,455 546,509 Q490,503 454,520 L0,515 Z");
    private static readonly Geometry HeadClip = Geometry.Parse("M548,30 H1160 V540 L967,576 Q998,622 923,671 C852,723 694,668 615,562 Q584,525 545,513 L539,439 565,414 547,365 Z");
    private static readonly Geometry Glint = Geometry.Parse("M0,-1 Q.1,-.12 .78,0 Q.1,.12 0,1 Q-.1,.12 -.78,0 Q-.1,-.12 0,-1 Z");

    private static readonly Brush Snow = Ball("#FFFFFF", "#F5FAFF", "#83C5FF");
    private static readonly Brush Shade = Ball("#FCFFFF", "#D5EDFF", "#529EE8");
    private static readonly Brush Coal = Ball("#56C2FF", "#0A4081", "#061B3F");
    private static readonly Brush Shadow = Fade("#C2020C22", "#0005142D");
    private static readonly Brush Spray = Fade("#BB9CEDFF", "#00268CFE");
    private static readonly Brush Powder = Fade("#FCF9FFFF", "#007DD5FF");
    private static readonly Brush Ice = new SolidColorBrush(Color.FromRgb(91, 214, 255));
    private static readonly Pen Rim = new(new SolidColorBrush(Color.FromArgb(120, 122, 205, 255)), 5);
    private static readonly Pen Ankle = new(Shade, 166) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
    private static readonly Brush Streak = new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(0, 24, 109, 255), 0),
        new(Color.FromArgb(180, 34, 157, 255), .56),
        new(Color.FromArgb(248, 112, 234, 255), .91),
        new(Colors.White, 1)
    }, new(0, 0), new(1, 0));

    static SnowRunner()
    {
        // The illustration and brushes are shared with the one-time WPF render thread.
        foreach (var resource in new Freezable[] { ScarfClip, HeadClip, Glint, Snow, Shade, Coal, Shadow, Spray, Powder, Ice, Rim, Ankle, Streak })
            resource.Freeze();
    }

    public SnowRunner()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Unloaded += (_, _) => SetRunning(false);
    }

    private static Brush Ball(string highlight, string mid, string rim)
    {
        var fill = new RadialGradientBrush { Center = new(.55, .4), GradientOrigin = new(.67, .22), RadiusX = .65, RadiusY = .67 };
        foreach (var (hex, at) in new[] { (highlight, 0d), (mid, .58), (rim, 1d) })
            fill.GradientStops.Add(new((Color)ColorConverter.ConvertFromString(hex), at));
        fill.Freeze();
        return fill;
    }

    private static Brush Fade(string inner, string outer) => new RadialGradientBrush(
        (Color)ColorConverter.ConvertFromString(inner), (Color)ColorConverter.ConvertFromString(outer));

    internal void SetRunning(bool enabled)
    {
        requested = enabled;
        if (enabled == IsRunning) return;
        if (enabled && cycle is null)
        {
            if (!preparing) _ = PrepareAsync();
            return;
        }
        step.BeginAnimation(MatrixTransform.MatrixProperty, enabled ? cycle!.Steps : null);
        InvalidateVisual();
    }

    private async Task PrepareAsync()
    {
        preparing = true;
        try
        {
            // Leave the original still visible while the first Home view is opening.
            var image = (ImageSource)FindResource("BrandImage");
            cycle = await Cycles.GetValue(image, RenderAsync);
            if (requested && IsLoaded && IsVisible) SetRunning(true);
        }
        catch (Exception error)
        {
            // A missing WPF imaging component must not interrupt VPN controls.
            System.Diagnostics.Trace.TraceWarning("Snow runner unavailable: " + error.GetType().Name);
        }
        finally { preparing = false; }
    }

    private static Task<Cycle> RenderAsync(ImageSource image)
    {
        var source = image.IsFrozen ? image : (ImageSource)image.GetAsFrozen();
        var result = new TaskCompletionSource<Cycle>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try { result.TrySetResult(CreateCycle(source)); }
            catch (Exception error) { result.TrySetException(error); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true, Name = "SnowRunner artwork" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return result.Task;
    }

    private static Cycle CreateCycle(ImageSource image)
    {
        // Draw the entire run once. Playback slides a single frozen texture behind
        // a fixed clip instead of uploading a new image or repainting particles.
        var steps = new MatrixAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(CycleMs), RepeatBehavior = RepeatBehavior.Forever
        };
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            for (var i = 0; i < FrameCount; i++)
            {
                var phase = (double)i / FrameCount;
                var x = i % Columns * PixelWidth;
                var y = i / Columns * PixelHeight;
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, PixelWidth, PixelHeight)));
                dc.PushTransform(new ScaleTransform(PixelWidth / CanvasBounds.Width, PixelHeight / CanvasBounds.Height));
                dc.PushTransform(new TranslateTransform(Wake, 0));
                DrawPose(dc, image, phase);
                dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
                steps.KeyFrames.Add(new DiscreteMatrixKeyFrame(new Matrix(1, 0, 0, 1, -x, -y), KeyTime.FromPercent(phase)));
            }
        }
        var pixels = new RenderTargetBitmap(Columns * PixelWidth, Rows * PixelHeight, 96, 96, PixelFormats.Pbgra32);
        pixels.Render(visual);
        pixels.Freeze();
        Timeline.SetDesiredFrameRate(steps, 30);
        steps.Freeze();
        return new(pixels, steps);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var size = Math.Min(ActualHeight, ActualWidth);
        if (!IsRunning || cycle is null)
        {
            dc.PushTransform(new TranslateTransform(ActualWidth - size, (ActualHeight - size) / 2));
            dc.PushTransform(new ScaleTransform(size / Size, size / Size));
            DrawResting(dc, (ImageSource)FindResource("BrandImage"));
            dc.Pop(); dc.Pop();
            return;
        }
        var width = size * PixelWidth / PixelHeight;
        dc.PushTransform(new TranslateTransform(ActualWidth - width, (ActualHeight - size) / 2));
        dc.PushTransform(new ScaleTransform(size / PixelHeight, size / PixelHeight));
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, PixelWidth, PixelHeight)));
        dc.PushTransform(step);
        dc.DrawImage(cycle.Sheet, new Rect(0, 0, Columns * PixelWidth, Rows * PixelHeight));
        dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
    }

    // One foot, sampled every second frame. The first four poses are the planted
    // part of the stride. The heel rises behind the body before swinging forward.
    private static readonly (double X, double Y, double Tilt)[] Stride =
    [
        (881, 1010, -21), (762, 1018, -5), (646, 1018, 3), (528, 1008, 20),
        (431, 974, 38), (392, 912, 50), (406, 878, 44), (474, 869, 29),
        (600, 893, 7), (743, 920, -15), (859, 923, -34), (908, 951, -36)
    ];

    private static void DrawFoot(DrawingContext dc, double phase, double lift, bool near)
    {
        var step = phase * Stride.Length;
        var a = Stride[(int)step % Stride.Length];
        var b = Stride[((int)step + 1) % Stride.Length];
        var t = step - Math.Floor(step);
        var x = a.X + (b.X - a.X) * t + (near ? -12 : 12);
        var y = a.Y + (b.Y - a.Y) * t - (near ? 0 : 10);
        var tilt = a.Tilt + (b.Tilt - a.Tilt) * t;
        // Both the hip and the join are always behind the belly, even at full extension.
        dc.DrawLine(Ankle, new(near ? 656 : 718, 828 + lift), new(x, y));
        dc.PushTransform(new RotateTransform(tilt, x, y));
        dc.DrawEllipse(near ? Snow : Shade, Rim, new(x, y), 128, 102);
        dc.Pop();
    }

    private static void DrawArm(DrawingContext dc, double phase, bool near)
    {
        var reach = .5 - .5 * Math.Cos(Math.Tau * phase);
        var swing = 4 * reach * (1 - reach);
        var hand = new Point((near ? 352 : 744) + (near ? 420 : 325) * reach,
            (near ? 636 : 654) + 116 * swing - 11 * reach);
        var shoulder = new Point(near ? 565 : 843, near ? 589 : 627);
        var elbow = new Point((near ? 407 : 724) + 224 * reach, 475 + 425 * reach + 100 * swing);
        var sleeve = new StreamGeometry();
        using (var path = sleeve.Open())
        {
            path.BeginFigure(shoulder, false, false);
            path.QuadraticBezierTo(elbow, hand, true, true);
        }
        var brush = near ? Snow : Shade;
        dc.DrawGeometry(null, new Pen(brush, 140) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, sleeve);
        dc.DrawEllipse(brush, Rim, hand, 88, 85);
    }

    private static void DrawResting(DrawingContext dc, ImageSource image)
    {
        dc.DrawEllipse(Shadow, null, new(699, Ground + 13), 340, 50);
        dc.DrawEllipse(Shade, Rim, new(835, Ground - 97), 126, 97);
        dc.DrawEllipse(Snow, Rim, new(566, Ground - 97), 126, 97);
        dc.PushTransform(new TranslateTransform(0, 40));
        dc.PushTransform(new RotateTransform(-10, 695, 703));
        DrawBody(dc, image, .25, 0, 0, 0);
        dc.Pop(); dc.Pop();
    }

    private static void DrawPose(DrawingContext dc, ImageSource image, double phase)
    {
        var beat = Math.Tau * phase * 2;
        var contact = Math.Cos(beat - 1.48);
        var lift = 35 * contact - 13;
        var other = (phase + .5) % 1;
        DrawWake(dc, phase);
        dc.DrawEllipse(Shadow, null, new(675, Ground + 13), 363 + 39 * contact, 52);
        DrawFoot(dc, other, lift, false);
        DrawFoot(dc, phase, lift, true);
        dc.PushTransform(new TranslateTransform(6 * Math.Sin(beat), lift));
        DrawBody(dc, image, phase, 6 * Math.Sin(beat - .9), 2.5 * Math.Sin(beat - 1.8), 13 * Math.Cos(Math.Tau * phase));
        dc.Pop();
    }

    private static void DrawBody(DrawingContext dc, ImageSource image, double phase, double scarf, double head, double twist)
    {
        void Layer(Geometry clip, double angle, double x, double y)
        {
            dc.PushTransform(new RotateTransform(angle, x, y));
            dc.PushClip(clip);
            dc.DrawImage(image, Sprite);
            dc.Pop(); dc.Pop();
        }
        Layer(ScarfClip, scarf, 557, 459);
        DrawArm(dc, (phase + .5) % 1, false);
        dc.DrawEllipse(Snow, Rim, new(696, 728), 241, 224);
        dc.DrawEllipse(Coal, null, new(828 + twist, 740), 35, 36);
        dc.DrawEllipse(Coal, null, new(791 + twist, 826), 32, 32);
        Layer(HeadClip, head, 732, 563);
        DrawArm(dc, phase, true);
    }

    private static void DrawWake(DrawingContext dc, double phase)
    {
        // Tapered cyan trails travel towards the left. Stagger their lifetimes
        // so that no two streaks disappear at the same time.
        dc.DrawEllipse(Spray, null, new(305, Ground + 3), 662, 33);
        // Two ribbons follow the scarf and feet. Their leading edges stay behind
        // the silhouette, while shorter glints move back through the slipstream.
        var beat = Math.Tau * phase * 2;
        void Ribbon(double x, double y, double length, double width, double rise)
        {
            var trail = new StreamGeometry();
            using (var path = trail.Open())
            {
                path.BeginFigure(new(x - length, y + rise), true, true);
                path.QuadraticBezierTo(new(x - length * .35, y - width * 1.4), new(x, y - width), true, true);
                path.BezierTo(new(x + 2.2 * width, y - width), new(x + width, y + width), new(x - width, y + width), true, true);
                path.QuadraticBezierTo(new(x - length * .4, y + width * .8), new(x - length, y + rise), true, true);
            }
            dc.PushOpacity(.26);
            dc.DrawGeometry(null, new Pen(Streak, width * .85), trail);
            dc.Pop();
            dc.DrawGeometry(Streak, null, trail);
        }
        Ribbon(272 + 19 * Math.Sin(beat), 667 + 26 * Math.Cos(beat), 718 + 78 * Math.Sin(beat), 17, 103);
        Ribbon(193 + 36 * Math.Cos(beat), 839 + 24 * Math.Sin(beat), 525 + 50 * Math.Cos(beat), 12, 72);
        void Dash(double x, double y, double length, double width, double slope)
        {
            var path = new StreamGeometry();
            using (var p = path.Open())
            {
                p.BeginFigure(new(x - length, y + slope), true, true);
                p.LineTo(new(x, y - width), true, false);
                p.QuadraticBezierTo(new(x + width * 2, y), new(x, y + width), true, false);
            }
            dc.DrawGeometry(Streak, null, path);
        }
        for (var i = 0; i < 5; i++)
        {
            var t = (phase * 2 + i * .38) % 1;
            var intensity = Math.Sin(Math.PI * t);
            dc.PushOpacity(intensity * (i % 2 == 0 ? .8 : .58));
            Dash(410 - t * 890, 476 + i * 126 + 93 * t, (i % 2 == 0 ? 283 : 158) * intensity, i % 2 == 0 ? 9 : 6, 32);
            dc.Pop();
        }
        // A small snow plume is released at toe-off, twice per stride. Each
        // crystal follows a ballistic arc and dissolves as it falls back down.
        for (var foot = 0; foot < 2; foot++)
        {
            var age = (phase + 1 - .25 + foot * .5) % 1;
            for (var i = 0; i < 11; i++)
            {
                var t = (age - i * .007) / (.53 + (i * 13 % 8) * .048);
                if (t <= 0 || t >= 1) continue;
                var x = 478 - (770 + i * 89 % 405) * t;
                var y = Ground - (72 + (i * 97 + foot * 41) % 219) * 4 * t * (1 - t);
                var radius = (9 + i * 11 % 10) * (1 - .45 * t);
                dc.PushOpacity(Math.Min(1, t * 9) * (1 - t * t));
                if (i % 3 == 0)
                {
                    dc.DrawEllipse(Spray, null, new(x, y), radius * 3, radius * 3);
                    dc.PushTransform(new TranslateTransform(x, y));
                    dc.PushTransform(new ScaleTransform(radius * 2.05, radius * 2.05));
                    dc.DrawGeometry(Brushes.White, null, Glint);
                    dc.Pop(); dc.Pop();
                }
                else dc.DrawEllipse(i % 2 == 0 ? Ice : Brushes.White, null, new(x, y), radius, radius);
                dc.Pop();
            }
            if (age >= .50) continue;
            var progress = age / .50;
            dc.PushOpacity(Math.Min(1, progress * 12) * Math.Pow(1 - progress, 1.22));
            for (var i = 0; i < 5; i++)
            {
                var radius = 46 + (70 + i * 13) * progress;
                dc.DrawEllipse(i % 2 == 0 ? Powder : Spray, null,
                    new(495 - progress * (420 + 100 * i), Ground - progress * (51 + i * 39)),
                    radius * 1.5, radius);
            }
            dc.Pop();
        }
    }
}
