using PokEV.Engine.Combos;

namespace PokEV.Engine.Ranges;

/// <summary>
/// Standard 169 starting-hand preflop strength ranking (from AA down to 32o),
/// enabling smooth 0%-100% preflop range selection sliders.
/// </summary>
public static class PreflopHandRanking
{
    /// <summary>
    /// All 169 canonical hand classes ordered from strongest (AA) to weakest (32o)
    /// based on standard all-in equity / playability order.
    /// </summary>
    public static IReadOnlyList<string> Ordered169 { get; } =
    [
        "AA", "KK", "QQ", "JJ", "AKs", "TT", "AQs", "AJs", "KQs", "AKo",
        "99", "ATs", "AQo", "KJs", "QJs", "KTs", "88", "A9s", "AJo", "QTs",
        "KQo", "JTs", "A8s", "K9s", "77", "ATo", "A7s", "KJo", "A5s", "Q9s",
        "T9s", "A6s", "A4s", "QJo", "K8s", "66", "A3s", "J9s", "KTo", "A9o",
        "T8s", "A2s", "K7s", "Q8s", "98s", "55", "K6s", "J8s", "QTo", "A8o",
        "87s", "K5s", "97s", "JTo", "A7o", "44", "K9o", "T9o", "Q7s", "K4s",
        "A5o", "76s", "T7s", "A6o", "86s", "33", "K3s", "Q6s", "A4o", "J7s",
        "Q9o", "K2s", "96s", "65s", "22", "A3o", "Q5s", "75s", "J9o", "T8o",
        "K8o", "A2o", "54s", "Q4s", "85s", "J6s", "T6s", "98o", "Q3s", "K7o",
        "64s", "74s", "Q2s", "J5s", "K6o", "87o", "53s", "95s", "Q8o", "J8o",
        "J4s", "T5s", "K5o", "63s", "J3s", "43s", "76o", "T4s", "97o", "84s",
        "J2s", "K4o", "52s", "T3s", "73s", "94s", "86o", "Q7o", "T7o", "K3o",
        "T2s", "62s", "42s", "93s", "J7o", "K2o", "65o", "96o", "Q6o", "83s",
        "54o", "92s", "75o", "32s", "72s", "82s", "Q5o", "85o", "Q4o", "J6o",
        "T6o", "64o", "Q3o", "53o", "74o", "J5o", "Q2o", "95o", "J4o", "43o",
        "63o", "T5o", "84o", "J3o", "52o", "T4o", "94o", "J2o", "73o", "T3o",
        "42o", "62o", "93o", "T2o", "83o", "92o", "32o", "72o", "82o"
    ];

    private static readonly HandRange[] PreparsedHands = [.. Ordered169.Select(RangeParser.Parse)];
    private static readonly int[] CumulativeCombos = BuildCumulativeCombos();

    /// <summary>
    /// Selects the top <paramref name="percentage"/> (0..100%) of preflop hands.
    /// Moving from 100% toward 0% progressively removes weakest hands down to AA (at small &gt; 0%),
    /// and returns Empty at 0%.
    /// </summary>
    public static HandRange GetTopPercentageRange(double percentage)
    {
        if (double.IsNaN(percentage) || percentage <= 0.0)
        {
            return HandRange.Empty;
        }

        if (percentage >= 100.0)
        {
            return HandRange.All;
        }

        double targetCombos = percentage / 100.0 * Combo.TotalCombos;
        var selected = new List<WeightedCombo>(1326);

        // Always keep AA when percentage > 0
        if (targetCombos <= PreparsedHands[0].Count)
        {
            return PreparsedHands[0];
        }

        for (int i = 0; i < PreparsedHands.Length; i++)
        {
            var cellRange = PreparsedHands[i];
            int prev = i == 0 ? 0 : CumulativeCombos[i - 1];
            int curr = CumulativeCombos[i];

            if (curr <= targetCombos || Math.Abs(curr - targetCombos) < Math.Abs(prev - targetCombos))
            {
                selected.AddRange(cellRange.Combos);
            }
            else
            {
                break;
            }
        }

        return HandRange.FromCombos(selected);
    }

    /// <summary>
    /// Selects starting hands falling inside the preflop strength interval [minPercentage, maxPercentage]
    /// (e.g., 5% to 20% removes the top ~5% strongest hands and keeps the 5%–20% band).
    /// </summary>
    public static HandRange GetPercentageIntervalRange(double minPercentage, double maxPercentage)
    {
        double min = double.IsNaN(minPercentage) ? 0.0 : Math.Clamp(minPercentage, 0.0, 100.0);
        double max = double.IsNaN(maxPercentage) ? 0.0 : Math.Clamp(maxPercentage, 0.0, 100.0);

        if (max <= 0.0 || max <= min)
        {
            return HandRange.Empty;
        }

        var upper = GetTopPercentageRange(max);
        if (min <= 0.0)
        {
            return upper;
        }

        var excludedLower = GetTopPercentageRange(min);
        if (excludedLower.IsEmpty)
        {
            return upper;
        }

        return upper.Filter(wc => !excludedLower.Contains(wc.Combo));
    }

    /// <summary>
    /// Estimates the closest preflop percentage (0..100) corresponding to the range's combo count.
    /// </summary>
    public static double EstimatePercentage(HandRange range)
    {
        ArgumentNullException.ThrowIfNull(range);
        return Math.Round(range.TotalWeight / Combo.TotalCombos * 100.0, 1);
    }

    private static int[] BuildCumulativeCombos()
    {
        var sums = new int[PreparsedHands.Length];
        int running = 0;
        for (int i = 0; i < PreparsedHands.Length; i++)
        {
            running += PreparsedHands[i].Count;
            sums[i] = running;
        }

        return sums;
    }
}
