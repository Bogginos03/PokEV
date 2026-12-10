using System.Windows;
using System.Windows.Controls;

namespace PokEV.Desktop.Controls;

/// <summary>
/// Arranges child elements horizontally in exact contiguous proportions defined by
/// ProportionalSegmentPanel.Fraction (0..1) so multi-filter fills and borders join seamlessly.
/// </summary>
public sealed class ProportionalSegmentPanel : Panel
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.RegisterAttached(
        "Fraction",
        typeof(double),
        typeof(ProportionalSegmentPanel),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsParentArrange));

    public static double GetFraction(DependencyObject obj) => (double)obj.GetValue(FractionProperty);
    public static void SetFraction(DependencyObject obj, double value) => obj.SetValue(FractionProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? 0.0 : availableSize.Width;
        double h = double.IsInfinity(availableSize.Height) ? 0.0 : availableSize.Height;

        foreach (UIElement child in InternalChildren)
        {
            double frac = Math.Clamp(GetFraction(child), 0.0, 1.0);
            child.Measure(new Size(w * frac, double.IsInfinity(availableSize.Height) ? double.PositiveInfinity : h));
            if (double.IsInfinity(availableSize.Height))
            {
                h = Math.Max(h, child.DesiredSize.Height);
            }
        }

        return new Size(w, h);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double x = 0.0;
        int count = InternalChildren.Count;
        for (int i = 0; i < count; i++)
        {
            UIElement child = InternalChildren[i];
            double frac = Math.Clamp(GetFraction(child), 0.0, 1.0);
            double width = i == count - 1
                ? Math.Max(0.0, finalSize.Width - x)
                : Math.Max(0.0, Math.Min(finalSize.Width - x, finalSize.Width * frac));

            child.Arrange(new Rect(x, 0.0, width, finalSize.Height));
            x += width;
        }

        return finalSize;
    }
}
