using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WarehouseInventory.Data.Services;

namespace WarehouseInventory.Desktop.Controls;

public class MovementChart : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<DailyPoint>), typeof(MovementChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<DailyPoint>? Points
    {
        get => (IReadOnlyList<DailyPoint>?)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    protected override void OnRender(DrawingContext context)
    {
        var points = Points;
        if (points is null || points.Count < 2 || ActualWidth < 80)
        {
            return;
        }

        var left = 44.0;
        var bottom = 26.0;
        var plotWidth = ActualWidth - left;
        var plotHeight = ActualHeight - bottom - 8;
        var peak = (double)Math.Max(1, points.Max(x => Math.Max(x.Receipts, x.Shipments)));
        var max = Math.Ceiling(peak / 4) * 4;

        var line = new Pen(new SolidColorBrush(Color.FromArgb(31, 236, 238, 251)), 1);
        var muted = (Brush)Application.Current.FindResource("MutedBrush");
        var typeface = new Typeface(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        for (var i = 0; i <= 4; i++)
        {
            var y = 8 + plotHeight - plotHeight * i / 4;
            context.DrawLine(line, new Point(left, y), new Point(ActualWidth, y));
            var label = new FormattedText((max * i / 4).ToString("0", CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, muted, dpi);
            context.DrawText(label, new Point(0, y - 7));
        }

        var step = Math.Max(1, points.Count / 8);
        for (var i = 0; i < points.Count; i += step)
        {
            var x = left + plotWidth * i / (points.Count - 1);
            var label = new FormattedText(points[i].Day.ToString("dd.MM", CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, muted, dpi);
            context.DrawText(label, new Point(x - label.Width / 2, ActualHeight - 16));
        }

        DrawSeries(context, points.Select(x => (double)x.Shipments).ToList(), left, plotWidth, plotHeight, max,
            (Brush)Application.Current.FindResource("BlueBrush"), 2, false);
        DrawSeries(context, points.Select(x => (double)x.Receipts).ToList(), left, plotWidth, plotHeight, max,
            (Brush)Application.Current.FindResource("AccentBrush"), 2.5, true);
    }

    private void DrawSeries(DrawingContext context, List<double> values, double left, double width, double height, double max, Brush brush, double thickness, bool area)
    {
        var points = new List<Point>();
        for (var i = 0; i < values.Count; i++)
        {
            points.Add(new Point(left + width * i / (values.Count - 1), 8 + height - height * values[i] / max));
        }

        var figure = new PathFigure { StartPoint = points[0] };
        for (var i = 1; i < points.Count; i++)
        {
            var middle = (points[i - 1].X + points[i].X) / 2;
            figure.Segments.Add(new BezierSegment(new Point(middle, points[i - 1].Y), new Point(middle, points[i].Y), points[i], true));
        }

        if (area)
        {
            var color = ((SolidColorBrush)brush).Color;
            var fill = new PathFigure { StartPoint = new Point(points[0].X, 8 + height), IsClosed = true };
            fill.Segments.Add(new LineSegment(points[0], false));
            foreach (var segment in figure.Segments)
            {
                fill.Segments.Add(segment);
            }

            fill.Segments.Add(new LineSegment(new Point(points[^1].X, 8 + height), false));
            var gradient = new LinearGradientBrush(Color.FromArgb(60, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 90);
            context.DrawGeometry(gradient, null, new PathGeometry([fill]));
        }

        context.DrawGeometry(null, new Pen(brush, thickness) { LineJoin = PenLineJoin.Round }, new PathGeometry([figure]));
    }
}
