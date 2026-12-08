using System.Globalization;

namespace PokEV.Engine.Evaluation;

/// <summary>
/// Uniform percentage formatting with 4 significant digits (e.g. 81.92 %, 12.45 %, 4.321 %, 0.4521 %)
/// and strict [0, 100] clamping.
/// </summary>
public static class PercentageFormatter
{
    public static double ClampPercent(double percent)
    {
        if (double.IsNaN(percent) || double.IsInfinity(percent))
        {
            return 0.0;
        }

        return Math.Clamp(percent, 0.0, 100.0);
    }

    public static double ClampUnit(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return 0.0;
        }

        return Math.Clamp(value, 0.0, 1.0);
    }

    public static string Format(double percent, bool spaceBeforePercent = true)
    {
        double v = ClampPercent(percent);
        string suffix = spaceBeforePercent ? " %" : "%";

        if (v < 1e-6)
        {
            return "0.000" + suffix;
        }

        int order = (int)Math.Floor(Math.Log10(v));
        int decimals = Math.Clamp(3 - order, 0, 6);
        double rounded = Math.Round(v, decimals, MidpointRounding.AwayFromZero);

        double upperBound = Math.Pow(10.0, order + 1);
        if (rounded >= upperBound - 1e-12)
        {
            order++;
            decimals = Math.Clamp(3 - order, 0, 6);
            rounded = Math.Round(v, decimals, MidpointRounding.AwayFromZero);
        }

        if (rounded >= 100.0)
        {
            rounded = 100.0;
            decimals = 1;
        }

        return rounded.ToString($"F{decimals}", CultureInfo.InvariantCulture) + suffix;
    }
}
