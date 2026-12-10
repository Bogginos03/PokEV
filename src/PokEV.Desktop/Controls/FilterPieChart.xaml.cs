using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PokEV.Desktop.Controls;

public sealed record PieSliceData(
    string Label,
    double Percentage,
    string PercentageText,
    Brush FillBrush);

public partial class FilterPieChart : UserControl
{
    private static readonly Brush DefaultGrayBrush = CreateFrozenBrush(0xCB, 0xD5, 0xE1);
    private static readonly Brush BadgeBgBrush = CreateFrozenBrush(0xF8, 0xFA, 0xFC, 0xEE);
    private static readonly Brush DarkTextBrush = CreateFrozenBrush(0x0F, 0x17, 0x2A);

    public static readonly DependencyProperty SlicesProperty = DependencyProperty.Register(
        nameof(Slices),
        typeof(IEnumerable<PieSliceData>),
        typeof(FilterPieChart),
        new PropertyMetadata(null, OnSlicesChanged));

    public FilterPieChart()
    {
        InitializeComponent();
        RenderPie();
    }

    public IEnumerable<PieSliceData>? Slices
    {
        get => (IEnumerable<PieSliceData>?)GetValue(SlicesProperty);
        set => SetValue(SlicesProperty, value);
    }

    private static void OnSlicesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FilterPieChart chart) return;

        if (e.OldValue is INotifyCollectionChanged oldObs)
        {
            oldObs.CollectionChanged -= chart.OnCollectionChanged;
        }

        if (e.NewValue is INotifyCollectionChanged newObs)
        {
            newObs.CollectionChanged += chart.OnCollectionChanged;
        }

        chart.RenderPie();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RenderPie();
    }

    private void RenderPie()
    {
        PieCanvas.Children.Clear();

        const double size = 348.0;
        const double center = size / 2.0;
        const double radius = (size / 2.0) - 24.0;

        var list = Slices?.Where(s => s.Percentage > 0.0001).ToList() ?? [];
        double total = list.Sum(s => s.Percentage);

        if (list.Count == 0 || total <= 0.0001)
        {
            AddFullCircle(center, radius, DefaultGrayBrush, "Aucun filtre sélectionné · 100.0 % non filtré");
            AddSliceLabelBadge(center, center, "Non filtré", "100.0 %", DefaultGrayBrush);
            return;
        }

        if (list.Count == 1 || list[0].Percentage / total >= 0.9999)
        {
            var single = list.OrderByDescending(s => s.Percentage).First();
            AddFullCircle(center, radius, single.FillBrush, $"{single.Label} : {single.PercentageText}");
            AddSliceLabelBadge(center, center, single.Label, single.PercentageText, single.FillBrush);
            return;
        }

        double currentAngleDeg = -90.0; // Start at 12 o'clock
        var labelRequests = new List<(double X, double Y, string Label, string Pct, Brush Border)>();

        foreach (var slice in list)
        {
            double sweepDeg = (slice.Percentage / total) * 360.0;
            if (sweepDeg <= 0.01) continue;

            if (sweepDeg >= 359.95)
            {
                AddFullCircle(center, radius, slice.FillBrush, $"{slice.Label} : {slice.PercentageText}");
                AddSliceLabelBadge(center, center, slice.Label, slice.PercentageText, slice.FillBrush);
                return;
            }

            double startRad = currentAngleDeg * Math.PI / 180.0;
            double endRad = (currentAngleDeg + sweepDeg) * Math.PI / 180.0;

            var startPt = new Point(center + radius * Math.Cos(startRad), center + radius * Math.Sin(startRad));
            var endPt = new Point(center + radius * Math.Cos(endRad), center + radius * Math.Sin(endRad));

            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(new Point(center, center), isFilled: true, isClosed: true);
                ctx.LineTo(startPt, isStroked: true, isSmoothJoin: false);
                ctx.ArcTo(
                    endPt,
                    new Size(radius, radius),
                    rotationAngle: 0.0,
                    isLargeArc: sweepDeg > 180.0,
                    sweepDirection: SweepDirection.Clockwise,
                    isStroked: true,
                    isSmoothJoin: false);
                ctx.LineTo(new Point(center, center), isStroked: true, isSmoothJoin: false);
            }
            geom.Freeze();

            PieCanvas.Children.Add(new Path
            {
                Data = geom,
                Fill = slice.FillBrush,
                Stroke = Brushes.White,
                StrokeThickness = 1.5,
                ToolTip = $"{slice.Label} : {slice.PercentageText}"
            });

            if (sweepDeg >= 10.0)
            {
                double midRad = (currentAngleDeg + sweepDeg / 2.0) * Math.PI / 180.0;
                double rLabel = sweepDeg >= 45.0 ? radius * 0.62 : radius * 0.78;
                double lx = center + rLabel * Math.Cos(midRad);
                double ly = center + rLabel * Math.Sin(midRad);
                labelRequests.Add((lx, ly, slice.Label, slice.PercentageText, slice.FillBrush));
            }

            currentAngleDeg += sweepDeg;
        }

        foreach (var req in labelRequests)
        {
            AddSliceLabelBadge(req.X, req.Y, req.Label, req.Pct, req.Border);
        }
    }

    private void AddSliceLabelBadge(double x, double y, string label, string pctText, Brush accentBrush)
    {
        string shortLabel = label.Length > 15 ? string.Concat(label.AsSpan(0, 14), "…") : label;

        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = shortLabel,
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            Foreground = DarkTextBrush,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        stack.Children.Add(new TextBlock
        {
            Text = pctText,
            FontSize = 9.0,
            FontWeight = FontWeights.SemiBold,
            Foreground = DarkTextBrush,
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var badge = new Border
        {
            Background = BadgeBgBrush,
            BorderBrush = accentBrush,
            BorderThickness = new Thickness(1.4),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(5, 2, 5, 2),
            Child = stack,
            IsHitTestVisible = false
        };

        badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = badge.DesiredSize.Width;
        double h = badge.DesiredSize.Height;

        double left = Math.Clamp(x - w / 2.0, 2.0, 348.0 - w - 2.0);
        double top = Math.Clamp(y - h / 2.0, 2.0, 348.0 - h - 2.0);
        Canvas.SetLeft(badge, left);
        Canvas.SetTop(badge, top);
        PieCanvas.Children.Add(badge);
    }

    private void AddFullCircle(double center, double radius, Brush fill, string tooltip)
    {
        var ellipse = new Ellipse
        {
            Width = radius * 2.0,
            Height = radius * 2.0,
            Fill = fill,
            Stroke = Brushes.White,
            StrokeThickness = 1.5,
            ToolTip = tooltip
        };
        Canvas.SetLeft(ellipse, center - radius);
        Canvas.SetTop(ellipse, center - radius);
        PieCanvas.Children.Add(ellipse);
    }

    private static Brush CreateFrozenBrush(byte r, byte g, byte b, byte a = 0xFF)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
