using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PokEV.Engine.Evaluation;

namespace PokEV.Desktop.Controls;

public partial class PerformanceChartControl : UserControl
{
    private static readonly SolidColorBrush GridLineBrush = CreateBrush(0xE2, 0xE8, 0xF0);
    private static readonly SolidColorBrush GoalLineBrush = CreateBrush(0x10, 0xB9, 0x81);
    private static readonly SolidColorBrush AxisTextBrush = CreateBrush(0x64, 0x74, 0x8B);
    private static readonly SolidColorBrush EquityBrush = CreateBrush(0x25, 0x63, 0xEB);
    private static readonly SolidColorBrush HitRateBrush = CreateBrush(0x05, 0x96, 0x69);
    private static readonly SolidColorBrush WhiteBrush = CreateBrush(0xFF, 0xFF, 0xFF);

    public static readonly DependencyProperty EquitySessionsProperty = DependencyProperty.Register(
        nameof(EquitySessions),
        typeof(IEnumerable<TrainingSessionRecord>),
        typeof(PerformanceChartControl),
        new PropertyMetadata(null, OnSeriesChanged));

    public static readonly DependencyProperty HitRateSessionsProperty = DependencyProperty.Register(
        nameof(HitRateSessions),
        typeof(IEnumerable<TrainingSessionRecord>),
        typeof(PerformanceChartControl),
        new PropertyMetadata(null, OnSeriesChanged));

    public static readonly DependencyProperty ShowEquityCurveProperty = DependencyProperty.Register(
        nameof(ShowEquityCurve),
        typeof(bool),
        typeof(PerformanceChartControl),
        new PropertyMetadata(true, OnSeriesChanged));

    public static readonly DependencyProperty ShowHitRateCurveProperty = DependencyProperty.Register(
        nameof(ShowHitRateCurve),
        typeof(bool),
        typeof(PerformanceChartControl),
        new PropertyMetadata(true, OnSeriesChanged));

    public PerformanceChartControl()
    {
        InitializeComponent();
    }

    public IEnumerable<TrainingSessionRecord>? EquitySessions
    {
        get => (IEnumerable<TrainingSessionRecord>?)GetValue(EquitySessionsProperty);
        set => SetValue(EquitySessionsProperty, value);
    }

    public IEnumerable<TrainingSessionRecord>? HitRateSessions
    {
        get => (IEnumerable<TrainingSessionRecord>?)GetValue(HitRateSessionsProperty);
        set => SetValue(HitRateSessionsProperty, value);
    }

    public bool ShowEquityCurve
    {
        get => (bool)GetValue(ShowEquityCurveProperty);
        set => SetValue(ShowEquityCurveProperty, value);
    }

    public bool ShowHitRateCurve
    {
        get => (bool)GetValue(ShowHitRateCurveProperty);
        set => SetValue(ShowHitRateCurveProperty, value);
    }

    private static void OnSeriesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PerformanceChartControl chart)
        {
            if (e.OldValue is INotifyCollectionChanged oldCol)
            {
                oldCol.CollectionChanged -= chart.OnCollectionChanged;
            }
            if (e.NewValue is INotifyCollectionChanged newCol)
            {
                newCol.CollectionChanged += chart.OnCollectionChanged;
            }
            chart.Redraw();
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Redraw();

    private void ChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        ChartCanvas.Children.Clear();

        var equityList = ShowEquityCurve
            ? (EquitySessions ?? []).OrderBy(s => s.CompletedAt).ToList()
            : [];
        var hitList = ShowHitRateCurve
            ? (HitRateSessions ?? []).OrderBy(s => s.CompletedAt).ToList()
            : [];
        var combined = equityList.Concat(hitList).OrderBy(s => s.CompletedAt).ToList();

        if (combined.Count == 0)
        {
            EmptyStateText.Visibility = Visibility.Visible;
            return;
        }

        EmptyStateText.Visibility = Visibility.Collapsed;

        double width = ChartCanvas.ActualWidth;
        double height = ChartCanvas.ActualHeight;
        if (width < 120 || height < 80) return;

        const double padLeft = 48;
        const double padRight = 20;
        const double padTop = 14;
        const double padBottom = 26;

        double plotW = Math.Max(10, width - padLeft - padRight);
        double plotH = Math.Max(10, height - padTop - padBottom);

        double maxData = combined.Max(s => s.TotalScore);
        double yMax = Math.Max(20.0, Math.Ceiling(Math.Max(maxData, 10.0) * 1.15 / 10.0) * 10.0);

        const int yTicks = 4;
        for (int i = 0; i <= yTicks; i++)
        {
            double val = yMax * i / yTicks;
            double y = padTop + plotH * (1.0 - (val / yMax));

            ChartCanvas.Children.Add(new Line
            {
                X1 = padLeft,
                X2 = padLeft + plotW,
                Y1 = y,
                Y2 = y,
                Stroke = i == 0 ? GoalLineBrush : GridLineBrush,
                StrokeThickness = i == 0 ? 1.5 : 1.0,
                StrokeDashArray = i == 0 ? [4, 3] : null
            });

            var label = new TextBlock
            {
                Text = i == 0 ? "0 · but" : val.ToString("0", CultureInfo.InvariantCulture),
                FontSize = 10,
                FontWeight = i == 0 ? FontWeights.Bold : FontWeights.Normal,
                Foreground = i == 0 ? GoalLineBrush : AxisTextBrush
            };
            Canvas.SetLeft(label, 2);
            Canvas.SetTop(label, y - 7);
            ChartCanvas.Children.Add(label);
        }

        // Balanced ordinal X spacing eliminates long artificial diagonal/flat jumps caused by irregular time gaps
        var indexLookup = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < combined.Count; i++)
        {
            indexLookup[combined[i].Id] = i;
        }

        double GetX(TrainingSessionRecord rec)
        {
            int n = combined.Count;
            if (n == 1)
            {
                return padLeft + plotW * 0.5;
            }

            int idx = indexLookup.TryGetValue(rec.Id, out int pos) ? pos : 0;
            if (n <= 5)
            {
                // Generous balanced margins when only a handful of sessions exist
                return padLeft + (idx + 0.5) / n * plotW;
            }

            return padLeft + (double)idx / (n - 1) * plotW;
        }

        double GetY(double score)
        {
            double norm = Math.Clamp(score / yMax, 0.0, 1.0);
            return padTop + plotH * (1.0 - norm);
        }

        if (combined.Count == 1)
        {
            AddXLabel($"S1 · {combined[0].CompletedAt.LocalDateTime:dd/MM}", GetX(combined[0]) - 26, height - 18);
        }
        else
        {
            AddXLabel($"S1 · {combined[0].CompletedAt.LocalDateTime:dd/MM}", GetX(combined[0]) - 8, height - 18);
            AddXLabel($"S{combined.Count} · {combined[^1].CompletedAt.LocalDateTime:dd/MM}", Math.Min(padLeft + plotW - 64, GetX(combined[^1]) - 30), height - 18);
        }

        if (ShowEquityCurve)
        {
            DrawSeries(equityList, "Équité Préflop / Flop", EquityBrush, GetX, GetY);
        }

        if (ShowHitRateCurve)
        {
            DrawSeries(hitList, "Lecture de Range / Hit-Rate", HitRateBrush, GetX, GetY);
        }
    }

    private void AddXLabel(string text, double x, double y)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 10,
            Foreground = AxisTextBrush
        };
        Canvas.SetLeft(tb, Math.Max(4, x));
        Canvas.SetTop(tb, y);
        ChartCanvas.Children.Add(tb);
    }

    private void DrawSeries(
        IReadOnlyList<TrainingSessionRecord> sessions,
        string seriesName,
        Brush strokeBrush,
        Func<TrainingSessionRecord, double> getX,
        Func<double, double> getY)
    {
        if (sessions.Count == 0) return;

        var points = new PointCollection(sessions.Count);
        foreach (var s in sessions)
        {
            points.Add(new Point(getX(s), getY(s.TotalScore)));
        }

        if (points.Count >= 2)
        {
            ChartCanvas.Children.Add(new Polyline
            {
                Points = points,
                Stroke = strokeBrush,
                StrokeThickness = 2.4,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
        }

        for (int i = 0; i < sessions.Count; i++)
        {
            var s = sessions[i];
            var pt = points[i];

            var dot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = strokeBrush,
                Stroke = WhiteBrush,
                StrokeThickness = 1.8,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{seriesName}\nDate : {s.CompletedAt.LocalDateTime:dd/MM/yyyy HH:mm}\nScore : {s.TotalScore:0.0} pts\nÉcart moy. : {PercentageFormatter.Format(s.AverageErrorPercent)}"
            };
            Canvas.SetLeft(dot, pt.X - 4.5);
            Canvas.SetTop(dot, pt.Y - 4.5);
            ChartCanvas.Children.Add(dot);
        }
    }

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var bsh = new SolidColorBrush(Color.FromRgb(r, g, b));
        bsh.Freeze();
        return bsh;
    }
}
