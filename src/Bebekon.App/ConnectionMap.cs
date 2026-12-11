using System.Globalization;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Bebekon.App;

/// <summary>Bundled country geometry, cached between frames; the only moving element is a light trail.</summary>
public sealed class ConnectionMap : FrameworkElement
{
    private sealed record Country(string Code, Point Center, Point[][] Rings);
    private static readonly Country[] Countries = Load();
    public static readonly DependencyProperty ServerNameProperty = DependencyProperty.Register(nameof(ServerName), typeof(string), typeof(ConnectionMap), new FrameworkPropertyMetadata("", Changed));
    public static readonly DependencyProperty OriginProperty = DependencyProperty.Register(nameof(Origin), typeof(GeoPoint), typeof(ConnectionMap), new FrameworkPropertyMetadata(null, Changed));
    public static readonly DependencyProperty DestinationProperty = DependencyProperty.Register(nameof(Destination), typeof(GeoPoint), typeof(ConnectionMap), new FrameworkPropertyMetadata(null, Changed));
    public static readonly DependencyProperty CountryCodeProperty = DependencyProperty.Register(nameof(CountryCode), typeof(string), typeof(ConnectionMap), new FrameworkPropertyMetadata("", Changed));
    public static readonly DependencyProperty ActiveProperty = DependencyProperty.Register(nameof(Active), typeof(bool), typeof(ConnectionMap), new FrameworkPropertyMetadata(false, MotionChanged));
    public static readonly DependencyProperty AnimationEnabledProperty = DependencyProperty.Register(nameof(AnimationEnabled), typeof(bool), typeof(ConnectionMap), new FrameworkPropertyMetadata(true, MotionChanged));
    public static readonly DependencyProperty LatencyProperty = DependencyProperty.Register(nameof(Latency), typeof(string), typeof(ConnectionMap), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LatencyMsProperty = DependencyProperty.Register(nameof(LatencyMs), typeof(long?), typeof(ConnectionMap), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    // Animate only the marker. The country paths, caption and brushes stay in WPF's retained drawing.
    private readonly MatrixTransform flight = new();
    private PathGeometry? flightPath;
    public string ServerName { get => (string)GetValue(ServerNameProperty); set => SetValue(ServerNameProperty, value); }
    public GeoPoint? Origin { get => (GeoPoint?)GetValue(OriginProperty); set => SetValue(OriginProperty, value); }
    public GeoPoint? Destination { get => (GeoPoint?)GetValue(DestinationProperty); set => SetValue(DestinationProperty, value); }
    public string CountryCode { get => (string)GetValue(CountryCodeProperty); set => SetValue(CountryCodeProperty, value); }
    public bool Active { get => (bool)GetValue(ActiveProperty); set => SetValue(ActiveProperty, value); }
    public bool AnimationEnabled { get => (bool)GetValue(AnimationEnabledProperty); set => SetValue(AnimationEnabledProperty, value); }
    public string Latency { get => (string)GetValue(LatencyProperty); set => SetValue(LatencyProperty, value); }
    public long? LatencyMs { get => (long?)GetValue(LatencyMsProperty); set => SetValue(LatencyMsProperty, value); }
    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(nameof(Mode), typeof(LatencyMode), typeof(ConnectionMap), new FrameworkPropertyMetadata(LatencyMode.Tcp, FrameworkPropertyMetadataOptions.AffectsRender));
    public LatencyMode Mode { get => (LatencyMode)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    private (string Code, StreamGeometry Shape)[]? projected;
    private Point? destination, departure;
    private Point bend;
    private StreamGeometry? beam;
    public ConnectionMap()
    {
        IsHitTestVisible = false; ClipToBounds = true;
        Loaded += (_, _) => UpdateMotion(); Unloaded += (_, _) => flight.BeginAnimation(MatrixTransform.MatrixProperty, null);
        IsVisibleChanged += (_, _) => UpdateMotion(); SizeChanged += (_, _) => { projected = null; InvalidateVisual(); };
    }
    private static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e) { var map = (ConnectionMap)d; map.projected = null; map.InvalidateVisual(); }
    private static void MotionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) { var map = (ConnectionMap)d; map.UpdateMotion(); map.InvalidateVisual(); }
    private void UpdateMotion()
    {
        flight.BeginAnimation(MatrixTransform.MatrixProperty, null);
        if (!IsLoaded || !IsVisible || !Active || !AnimationEnabled || flightPath is null) return;
        var animation = new MatrixAnimationUsingPath
        {
            PathGeometry = flightPath, Duration = TimeSpan.FromSeconds(2.8), RepeatBehavior = RepeatBehavior.Forever
        };
        Timeline.SetDesiredFrameRate(animation, 30);
        flight.BeginAnimation(MatrixTransform.MatrixProperty, animation);
    }
    private static Country[] Load()
    {
        using var stream = typeof(ConnectionMap).Assembly.GetManifestResourceStream("Bebekon.World.json")!;
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.EnumerateArray().Select(o => {
            var code = o.GetProperty("code").GetString()!;
            if (code == "-99") code = o.GetProperty("name").GetString() switch { "France" => "FR", "Norway" => "NO", "Kosovo" => "XK", _ => "" };
            var coordinates = o.GetProperty("coordinates");
            var polygons = o.GetProperty("type").GetString() == "Polygon" ? new[] { coordinates } : coordinates.EnumerateArray().ToArray();
            var rings = polygons.SelectMany(p => p.EnumerateArray()).Select(r => r.EnumerateArray().Select(p => new Point(p[0].GetDouble(), p[1].GetDouble())).ToArray()).ToArray();
            return new Country(code, new(o.GetProperty("x").GetDouble(), o.GetProperty("y").GetDouble()), rings);
        }).ToArray();
    }
    private void Project()
    {
        var code = string.IsNullOrEmpty(CountryCode) ? CountryInfo.Resolve(ServerName) : CountryCode;
        var selected = string.IsNullOrEmpty(code) ? null : Countries.FirstOrDefault(c => c.Code == code);
        var target = Destination ?? (selected is null ? null : new GeoPoint(selected.Center.X, selected.Center.Y));
        var route = MapLocation.Viewport(target, Origin);
        var scale = Math.Min(ActualWidth * .84 / route.LongitudeSpan, ActualHeight * .80 / route.LatitudeSpan);
        Point At(Point p) => new(MapLocation.LongitudeDelta(p.X - route.Longitude) * scale + ActualWidth * .5, (route.Latitude - p.Y) * scale + ActualHeight * .52);
        var viewport = new Rect(-1, -1, ActualWidth + 2, ActualHeight + 2);
        projected = Countries.Select(c => {
            var shape = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (var path = shape.Open()) foreach (var ring in c.Rings) {
                var previousX = 0d;
                for (var i = 0; i < ring.Length; i++)
                {
                    var point = At(ring[i]);
                    if (i == 0 || Math.Abs(point.X - previousX) > 180 * scale) path.BeginFigure(point, true, true);
                    else path.LineTo(point, true, false);
                    previousX = point.X;
                }
            }
            shape.Freeze(); return (c.Code, Shape: shape);
        }).Where(c => viewport.IntersectsWith(c.Shape.Bounds)).ToArray();
        destination = target is null ? null : At(new(target.Longitude, target.Latitude));
        departure = Origin is null ? null : At(new(Origin.Longitude, Origin.Latitude));
        beam = null; flightPath = null;
        if (destination is { } end && departure is { } start) {
            bend = new((start.X + end.X) / 2, Math.Max(18, Math.Min(start.Y, end.Y) - Math.Clamp(Math.Abs(start.X - end.X) * .2, 44, 78)));
            beam = new StreamGeometry(); using (var p = beam.Open()) { p.BeginFigure(start, false, false); p.QuadraticBezierTo(bend, end, true, false); } beam.Freeze();
            flightPath = PathGeometry.CreateFromGeometry(beam); flightPath.Freeze();
        }
        UpdateMotion();
    }
    private static SolidColorBrush Brush(byte alpha, byte r = 28, byte g = 165, byte b = 255) { var brush = new SolidColorBrush(Color.FromArgb(alpha, r, g, b)); brush.Freeze(); return brush; }
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 2 || ActualHeight < 2) return;
        if (projected is null) Project();
        var code = string.IsNullOrEmpty(CountryCode) ? CountryInfo.Resolve(ServerName) : CountryCode;
        var land = Brush(170, 13, 58, 104); var outline = new Pen(Brush(160, 26, 81, 130), .65);
        foreach (var c in projected!) dc.DrawGeometry(!string.IsNullOrEmpty(code) && c.Code == code ? Brush(180, 18, 101, 202) : land, outline, c.Shape);
        if (departure is { } origin) {
            dc.DrawEllipse(Brush(55), null, origin, 22, 22);
            dc.DrawEllipse(Brush(250), new Pen(Brushes.White, 2), origin, 9, 9);
            dc.DrawEllipse(Brushes.White, null, origin, 3, 3);
            var you = new FormattedText(I18n.T("Вы", "You"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(you, new(origin.X - you.Width / 2, origin.Y + 14));
        }
        if (destination is not { } end) return;
        if (Active && beam is not null) {
            dc.DrawGeometry(null, new Pen(Brush(20), 13), beam); dc.DrawGeometry(null, new Pen(Brush(50), 6), beam); dc.DrawGeometry(null, new Pen(Brush(240, 43, 184, 255), 1.8), beam);
            if (AnimationEnabled)
            {
                dc.PushTransform(flight);
                dc.DrawEllipse(Brush(50), null, default, 12, 12);
                dc.DrawEllipse(Brushes.White, null, default, 3, 3);
                dc.Pop();
            }
        }
        dc.DrawEllipse(Brush(50), null, end, 13, 13); dc.DrawEllipse(Brush(240), new Pen(Brushes.White, 1.5), end, 4, 4);
        var name = CountryInfo.Resolve(ServerName) is null && !string.IsNullOrEmpty(CountryCode) ? CountryInfo.CountryName(CountryCode, I18n.English) : CountryInfo.DisplayName(ServerName);
        var caption = name + (LatencyMs is null ? "" : " · " + Latency);
        var label = new FormattedText(caption, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = 180, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        if (LatencyMs is not null) label.SetForegroundBrush((Brush)Application.Current.Resources[LatencyDisplay.Quality(LatencyMs, Mode) switch { LatencyQuality.Good => "PingGood", LatencyQuality.Moderate => "PingModerate", _ => "PingPoor" }], name.Length, caption.Length - name.Length);
        var rect = new Rect(Math.Clamp(end.X - (label.Width + 18) / 2, 10, Math.Max(10, ActualWidth - label.Width - 25)), Math.Clamp(end.Y - 43, 9, Math.Max(9, ActualHeight - 40)), label.Width + 18, 27);
        dc.DrawRoundedRectangle(Brush(240, 7, 27, 51), new Pen(Brush(220), .8), rect, 10, 10); dc.DrawText(label, new(rect.X + 9, rect.Y + 5));
    }
}
