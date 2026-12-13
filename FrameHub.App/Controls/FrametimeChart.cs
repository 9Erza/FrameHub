using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services.Benchmarking;

namespace FrameHub.App.Controls;

using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfPen = System.Windows.Media.Pen;
using WpfPoint = System.Windows.Point;

public sealed class FrametimeChart : FrameworkElement
{
    private BenchmarkChartPoint? _hoverPoint;

    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<BenchmarkChartPoint>), typeof(FrametimeChart),
        new FrameworkPropertyMetadata(Array.Empty<BenchmarkChartPoint>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<BenchmarkChartPoint> Points
    {
        get => (IReadOnlyList<BenchmarkChartPoint>)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    public static readonly DependencyProperty OverlayPointsProperty = DependencyProperty.Register(
        nameof(OverlayPoints), typeof(IReadOnlyList<BenchmarkChartPoint>), typeof(FrametimeChart),
        new FrameworkPropertyMetadata(Array.Empty<BenchmarkChartPoint>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<BenchmarkChartPoint> OverlayPoints
    {
        get => (IReadOnlyList<BenchmarkChartPoint>)GetValue(OverlayPointsProperty);
        set => SetValue(OverlayPointsProperty, value);
    }

    public FrametimeChart()
    {
        MinHeight = 220;
        MouseMove += OnMouseMove;
        MouseLeave += (_, _) =>
        {
            _hoverPoint = null;
            ToolTip = null;
            InvalidateVisual();
        };
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        // Transparent, so the whole chart reacts to the pointer and sits on its card.
        drawingContext.DrawRectangle(WpfBrushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Points.Count == 0 || ActualWidth < 80 || ActualHeight < 80) return;

        WpfBrush accent = Resource("BrushAccentPrimary", WpfBrushes.DeepSkyBlue);
        // Two series read as before and after: the first recedes to grey, the second takes the accent.
        WpfBrush line = OverlayPoints.Count > 0 ? Resource("BrushTextMuted", WpfBrushes.Gray) : accent;
        Rect plot = PlotArea();
        double maxX = Math.Max(LastSecond(Points), LastSecond(OverlayPoints));
        double step = GridStep(Math.Max(Slowest(Points), Slowest(OverlayPoints)));
        double maxY = step * GridSteps;
        DrawGrid(drawingContext, plot, step);

        drawingContext.PushClip(new RectangleGeometry(plot));
        drawingContext.DrawGeometry(null, new WpfPen(line, 1.5), BuildLine(Points, plot, maxX, maxY));
        if (OverlayPoints.Count > 0)
        {
            drawingContext.DrawGeometry(null, new WpfPen(accent, 1.5), BuildLine(OverlayPoints, plot, maxX, maxY));
        }
        if (_hoverPoint is BenchmarkChartPoint hoverPoint)
        {
            WpfPoint marker = Map(hoverPoint, plot, maxX, maxY);
            drawingContext.DrawEllipse(Resource("BrushSurface", WpfBrushes.Black), new WpfPen(line, 2), marker, 4.5, 4.5);
        }
        drawingContext.Pop();
    }

    private static double LastSecond(IReadOnlyList<BenchmarkChartPoint> points) =>
        points.Count > 0 ? points[^1].ElapsedSeconds : 0;

    private static double Slowest(IReadOnlyList<BenchmarkChartPoint> points) =>
        points.Count > 0 ? points.Max(point => point.FrameTimeMs) : 0;

    private static StreamGeometry BuildLine(IReadOnlyList<BenchmarkChartPoint> points, Rect plot, double maxX, double maxY)
    {
        IReadOnlyList<BenchmarkChartPoint> rendered = BenchmarkChartData.DownsampleMinMax(points, Math.Max(1, (int)plot.Width));
        var geometry = new StreamGeometry();
        using (StreamGeometryContext context = geometry.Open())
        {
            for (int index = 0; index < rendered.Count; index++)
            {
                WpfPoint point = Map(rendered[index], plot, maxX, maxY);
                if (index == 0) context.BeginFigure(point, false, false); else context.LineTo(point, true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private const int GridSteps = 3;
    private const double LabelWidth = 44;

    /// <summary>Three equal steps of 8 ms or a multiple of it, enough for the slowest frame.</summary>
    internal static double GridStep(double slowestMs) => 8 * Math.Max(1, Math.Ceiling(slowestMs / (8 * GridSteps)));

    private Rect PlotArea() => new(LabelWidth, 8, Math.Max(1, ActualWidth - LabelWidth - 4), Math.Max(1, ActualHeight - 16));

    private void DrawGrid(DrawingContext context, Rect plot, double step)
    {
        var pen = new WpfPen(Resource("BrushBorderSubtle", new SolidColorBrush(WpfColor.FromRgb(42, 46, 55))), 1);
        WpfBrush text = Resource("BrushTextMuted", WpfBrushes.Gray);
        for (int index = 0; index <= GridSteps; index++)
        {
            double y = plot.Bottom - (double)index / GridSteps * plot.Height;
            context.DrawLine(pen, new WpfPoint(plot.Left, y), new WpfPoint(plot.Right, y));
            string label = (index * step).ToString("0", System.Globalization.CultureInfo.CurrentCulture);
            DrawText(context, index == GridSteps ? label + " ms" : label, text, new WpfPoint(0, y - 7));
        }
    }

    private void OnMouseMove(object sender, WpfMouseEventArgs e)
    {
        if (Points.Count == 0 || ActualWidth < 80) return;
        Rect plot = PlotArea();
        double x = Math.Clamp((e.GetPosition(this).X - plot.Left) / plot.Width, 0, 1) * Math.Max(LastSecond(Points), LastSecond(OverlayPoints));
        BenchmarkChartPoint nearest = Points.MinBy(point => Math.Abs(point.ElapsedSeconds - x));
        _hoverPoint = nearest;
        ToolTip = string.Format(System.Globalization.CultureInfo.CurrentCulture, "{0:0.000} s  ·  {1:0.00} ms", nearest.ElapsedSeconds, nearest.FrameTimeMs);
        InvalidateVisual();
    }

    private static WpfPoint Map(BenchmarkChartPoint point, Rect plot, double maxX, double maxY) => new(
        plot.Left + point.ElapsedSeconds / Math.Max(maxX, double.Epsilon) * plot.Width,
        plot.Bottom - Math.Min(point.FrameTimeMs, maxY) / maxY * plot.Height);

    private WpfBrush Resource(string key, WpfBrush fallback) => TryFindResource(key) as WpfBrush ?? fallback;

    private void DrawText(DrawingContext context, string text, WpfBrush brush, WpfPoint point)
    {
        System.Windows.Media.FontFamily fontFamily = TryFindResource("FrameHubFontFamily") as System.Windows.Media.FontFamily ?? new System.Windows.Media.FontFamily("Segoe UI");
        context.DrawText(
            new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight, new Typeface(fontFamily, FontStyles.Normal, FontWeights.Medium, FontStretches.Normal), 12, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip),
            point);
    }
}
