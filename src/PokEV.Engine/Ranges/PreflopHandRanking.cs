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
    /// matching Equilab's default preflop ranking (equity vs 3 random hands).
    /// </summary>
    public static IReadOnlyList<string> Ordered169 { get; } =
    [
        "AA", "KK", "QQ", "JJ", "TT", "AKs", "99", "AQs", "AJs", "AKo",
        "KQs", "88", "ATs", "AQo", "KJs", "QJs", "KTs", "KQo", "AJo", "QTs",
        "A9s", "77", "JTs", "ATo", "KJo", "A8s", "K9s", "QJo", "KTo", "A7s",
        "Q9s", "A5s", "66", "J9s", "QTo", "A9o", "T9s", "A6s", "A4s", "JTo",
        "K8s", "A3s", "K7s", "A8o", "Q8s", "K9o", "A2s", "K6s", "J8s", "T8s",
        "A7o", "55", "Q9o", "98s", "K5s", "A5o", "J9o", "K4s", "T9o", "Q7s",
        "A6o", "A4o", "Q6s", "K8o", "J7s", "T7s", "K3s", "97s", "87s", "K7o",
        "44", "Q8o", "A3o", "Q5s", "K2s", "J8o", "Q4s", "A2o", "J6s", "T8o",
        "K6o", "98o", "76s", "T6s", "86s", "Q3s", "96s", "J5s", "K5o", "Q2s",
        "33", "Q7o", "J4s", "65s", "J7o", "T7o", "75s", "K4o", "J3s", "T5s",
        "Q6o", "85s", "97o", "95s", "87o", "K3o", "J2s", "T4s", "54s", "Q5o",
        "K2o", "64s", "T3s", "22", "74s", "Q4o", "T2s", "84s", "76o", "94s",
        "J6o", "86o", "T6o", "53s", "96o", "93s", "Q3o", "J5o", "63s", "43s",
        "92s", "Q2o", "73s", "83s", "J4o", "65o", "75o", "52s", "82s", "J3o",
        "95o", "T5o", "85o", "42s", "T4o", "54o", "62s", "72s", "J2o", "32s",
        "64o", "T3o", "74o", "T2o", "84o", "94o", "53o", "93o", "63o", "43o",
        "92o", "73o", "83o", "52o", "82o", "62o", "42o", "72o", "32o"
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
