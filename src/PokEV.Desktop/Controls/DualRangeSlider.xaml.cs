using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PokEV.Desktop.Controls;

public partial class DualRangeSlider : UserControl
{
    private enum ActiveDragThumb
    {
        None,
        Lower,
        Upper
    }

    private const double ThumbRadius = 7.0;
    private ActiveDragThumb _activeThumb = ActiveDragThumb.None;

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum),
        typeof(double),
        typeof(DualRangeSlider),
        new PropertyMetadata(0.0, OnLayoutPropertyChanged));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum),
        typeof(double),
        typeof(DualRangeSlider),
        new PropertyMetadata(100.0, OnLayoutPropertyChanged));

    public static readonly DependencyProperty LowerValueProperty = DependencyProperty.Register(
        nameof(LowerValue),
        typeof(double),
        typeof(DualRangeSlider),
        new FrameworkPropertyMetadata(
            0.0,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnLayoutPropertyChanged));

    public static readonly DependencyProperty UpperValueProperty = DependencyProperty.Register(
        nameof(UpperValue),
        typeof(double),
        typeof(DualRangeSlider),
        new FrameworkPropertyMetadata(
            20.0,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnLayoutPropertyChanged));

    public DualRangeSlider()
    {
        InitializeComponent();
    }

    public event EventHandler? DragStarted;
    public event EventHandler? DragCompleted;

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double LowerValue
    {
        get => (double)GetValue(LowerValueProperty);
        set => SetValue(LowerValueProperty, value);
    }

    public double UpperValue
    {
        get => (double)GetValue(UpperValueProperty);
        set => SetValue(UpperValueProperty, value);
    }

    private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is DualRangeSlider slider)
        {
            slider.UpdateVisualPositions();
        }
    }

    private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateVisualPositions();
    }

    private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        double width = TrackCanvas.ActualWidth;
        if (width <= ThumbRadius * 2) return;

        Point pos = e.GetPosition(TrackCanvas);
        double lowerX = ValueToX(LowerValue, width);
        double upperX = ValueToX(UpperValue, width);

        double distLower = Math.Abs(pos.X - lowerX);
        double distUpper = Math.Abs(pos.X - upperX);

        if (Math.Abs(LowerValue - UpperValue) < 0.05)
        {
            _activeThumb = pos.X > upperX ? ActiveDragThumb.Upper : ActiveDragThumb.Lower;
        }
        else
        {
            _activeThumb = distLower <= distUpper ? ActiveDragThumb.Lower : ActiveDragThumb.Upper;
        }

        DragStarted?.Invoke(this, EventArgs.Empty);
        RootGrid.CaptureMouse();
        Panel.SetZIndex(LowerThumb, _activeThumb == ActiveDragThumb.Lower ? 2 : 1);
        Panel.SetZIndex(UpperThumb, _activeThumb == ActiveDragThumb.Upper ? 2 : 1);
        ApplyPointerPosition(pos.X);
        e.Handled = true;
    }

    private void RootGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (_activeThumb == ActiveDragThumb.None) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            FinishDrag(e.GetPosition(TrackCanvas).X);
            return;
        }
        ApplyPointerPosition(e.GetPosition(TrackCanvas).X);
    }

    private void RootGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_activeThumb == ActiveDragThumb.None) return;

        FinishDrag(e.GetPosition(TrackCanvas).X);
        e.Handled = true;
    }

    private void FinishDrag(double x)
    {
        ApplyPointerPosition(x);
        _activeThumb = ActiveDragThumb.None;
        if (RootGrid.IsMouseCaptured)
        {
            RootGrid.ReleaseMouseCapture();
        }
        DragCompleted?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyPointerPosition(double x)
    {
        double width = TrackCanvas.ActualWidth;
        double usable = Math.Max(1.0, width - ThumbRadius * 2);
        double clampedX = Math.Clamp(x - ThumbRadius, 0.0, usable);
        double ratio = clampedX / usable;
        double value = Math.Round(Minimum + ratio * (Maximum - Minimum), 1);

        if (_activeThumb == ActiveDragThumb.Lower)
        {
            LowerValue = Math.Clamp(value, Minimum, UpperValue);
        }
        else if (_activeThumb == ActiveDragThumb.Upper)
        {
            UpperValue = Math.Clamp(value, LowerValue, Maximum);
        }

        UpdateVisualPositions();
    }

    private double ValueToX(double value, double totalWidth)
    {
        double span = Math.Max(0.0001, Maximum - Minimum);
        double ratio = Math.Clamp((value - Minimum) / span, 0.0, 1.0);
        double usable = Math.Max(1.0, totalWidth - ThumbRadius * 2);
        return ThumbRadius + ratio * usable;
    }

    private void UpdateVisualPositions()
    {
        double width = TrackCanvas.ActualWidth;
        if (width <= 0) return;

        double lowX = ValueToX(LowerValue, width);
        double highX = ValueToX(UpperValue, width);
        if (highX < lowX) highX = lowX;

        Canvas.SetLeft(RedSegment, 0.0);
        RedSegment.Width = Math.Max(0.0, lowX);

        Canvas.SetLeft(GreenSegment, lowX);
        GreenSegment.Width = Math.Max(0.0, highX - lowX);

        Canvas.SetLeft(BlueSegment, highX);
        BlueSegment.Width = Math.Max(0.0, width - highX);

        Canvas.SetLeft(LowerThumb, lowX - ThumbRadius);
        Canvas.SetLeft(UpperThumb, highX - ThumbRadius);
    }
}
