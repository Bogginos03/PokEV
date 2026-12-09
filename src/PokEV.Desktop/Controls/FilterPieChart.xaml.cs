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

        const double size = 174.0;
        const double center = size / 2.0;
        const double radius = (size / 2.0) - 4.0;

        var list = Slices?.Where(s => s.Percentage > 0.0001).ToList() ?? [];
        double total = list.Sum(s => s.Percentage);

        if (list.Count == 0 || total <= 0.0001)
        {
            AddFullCircle(center, radius, DefaultGrayBrush, "Aucun filtre sélectionné (100.0 % non filtré)");
            return;
        }

        if (list.Count == 1 || list[0].Percentage / total >= 0.9999)
        {
            var single = list.OrderByDescending(s => s.Percentage).First();
            AddFullCircle(center, radius, single.FillBrush, $"{single.Label} : {single.PercentageText}");
            return;
        }

        double currentAngleDeg = -90.0; // Start at 12 o'clock
        foreach (var slice in list)
        {
            double sweepDeg = (slice.Percentage / total) * 360.0;
            if (sweepDeg <= 0.01) continue;

            if (sweepDeg >= 359.95)
            {
                AddFullCircle(center, radius, slice.FillBrush, $"{slice.Label} : {slice.PercentageText}");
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

            currentAngleDeg += sweepDeg;
        }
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

    private static Brush CreateFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
