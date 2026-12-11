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
        "AA", "KK", "QQ", "JJ", "TT", "AKs", "99", "AQs", "AKo", "AJs",
        "KQs", "88", "ATs", "AQo", "KJs", "QJs", "KTs", "AJo", "KQo", "77",
        "A9s", "QTs", "ATo", "JTs", "KJo", "A8s", "K9s", "KTo", "A7s", "QJo",
        "Q9s", "A5s", "66", "QTo", "A6s", "J9s", "A9o", "T9s", "A4s", "JTo",
        "K8s", "A3s", "A8o", "K7s", "Q8s", "K9o", "A2s", "J8s", "55", "A7o",
        "K6s", "T8s", "98s", "Q9o", "K5s", "J9o", "A5o", "Q7s", "T9o", "K4s",
        "A6o", "K8o", "Q6s", "A4o", "J7s", "T7s", "K3s", "97s", "87s", "44",
        "A3o", "Q5s", "K7o", "K2s", "Q8o", "A2o", "J8o", "Q4s", "J6s", "T8o",
        "K6o", "76s", "86s", "96s", "T6s", "98o", "Q3s", "J5s", "Q2s", "K5o",
        "33", "J4s", "Q7o", "65s", "75s", "K4o", "J7o", "T7o", "Q6o", "85s",
        "T5s", "J3s", "95s", "87o", "97o", "54s", "K3o", "T4s", "J2s", "Q5o",
        "T3s", "K2o", "64s", "74s", "22", "76o", "Q4o", "T2s", "84s", "J6o",
        "94s", "T6o", "86o", "53s", "96o", "Q3o", "93s", "J5o", "63s", "43s",
        "J4o", "92s", "Q2o", "73s", "75o", "83s", "65o", "52s", "85o", "82s",
        "T5o", "J3o", "95o", "42s", "54o", "62s", "T4o", "J2o", "72s", "64o",
        "T3o", "32s", "74o", "T2o", "84o", "94o", "53o", "93o", "63o", "43o",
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
