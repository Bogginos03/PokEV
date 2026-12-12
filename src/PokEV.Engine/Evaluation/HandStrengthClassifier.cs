using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Ranges;

namespace PokEV.Engine.Evaluation;

public enum HandStrengthBucket
{
    Nuts = 0,
    StrongHand = 1,
    MediumHand = 2,
    BluffCatchSdv = 3,
    Draw = 4,
    Trash = 5
}

/// <summary>
/// Semantic hand classification into 6 poker decision buckets used for intelligent
/// filter auto-naming, Villain fold thresholds, and Value Cut risk analysis.
/// </summary>
public static class HandStrengthClassifier
{
    public static string GetBucketLabel(HandStrengthBucket bucket) =>
        bucket switch
        {
            HandStrengthBucket.Nuts => "Nuts",
            HandStrengthBucket.StrongHand => "Main forte",
            HandStrengthBucket.MediumHand => "Main moyenne",
            HandStrengthBucket.BluffCatchSdv => "Bluff catch / SDV",
            HandStrengthBucket.Draw => "Draw",
            _ => "Trash"
        };

    public static double GetDefaultFoldThresholdPercentPot(HandStrengthBucket bucket) =>
        bucket switch
        {
            HandStrengthBucket.Nuts => 0.0,           // Infinity (∞): Nuts never fold by default
            HandStrengthBucket.StrongHand => 150.0,   // Calls up to 150% pot
            HandStrengthBucket.Draw => 75.0,          // Calls up to 75% pot
            HandStrengthBucket.MediumHand => 65.0,    // Folds vs big overbets / large bets
            HandStrengthBucket.BluffCatchSdv => 40.0, // Folds when bet >= 40% pot
            _ => 20.0                                 // Trash folds even to small ~20-25% pot bets
        };

    // Aggregate keys ("two_pair_plus", "river_trips_plus"...) come from the preflop/river stats lists.
    public static HandStrengthBucket ClassifyCategoryKey(string categoryKey) =>
        (categoryKey.StartsWith("river_", StringComparison.Ordinal) ? categoryKey[6..] : categoryKey) switch
        {
            "straight_flush" or "quads" or "quads_plus" or "full_house" or "full_plus" or "flush" or "straight" => HandStrengthBucket.Nuts,
            "set" or "trips" or "trips_plus" or "two_pair" or "two_pair_plus" => HandStrengthBucket.StrongHand,
            "overpair" or "top_pair" or "mid_pair" or "top_pair_plus" or "one_pair_plus" or "any_pair" => HandStrengthBucket.MediumHand,
            "underpair" => HandStrengthBucket.BluffCatchSdv,
            "flush_draw" or "oesd" or "gutshot" or "combo_draw" or "straight_draw" => HandStrengthBucket.Draw,
            _ => HandStrengthBucket.Trash
        };

    /// <summary>
    /// Classifies each combo into its dominant bucket given concrete board category matches.
    /// </summary>
    public static Dictionary<short, HandStrengthBucket> BuildComboBucketMap(
        HandRange inputRange,
        IReadOnlyList<PostflopCategoryResult> categories,
        IReadOnlyList<Card>? board = null)
    {
        var map = new Dictionary<short, HandStrengthBucket>(inputRange.Count);
        var byKey = categories.ToDictionary(c => c.Key, StringComparer.Ordinal);

        var idLookup = new Dictionary<string, HashSet<short>>(byKey.Count, StringComparer.Ordinal);
        foreach (var kvp in byKey)
        {
            idLookup[kvp.Key] = [.. kvp.Value.MatchingCombos.Select(c => c.Id)];
        }

        bool hasFullFlushOrStraight =
            idLookup.TryGetValue("straight_flush", out var sfSet) && sfSet.Count > 0 ||
            idLookup.TryGetValue("quads", out var qSet) && qSet.Count > 0 ||
            idLookup.TryGetValue("full_house", out var fhSet) && fhSet.Count > 0 ||
            idLookup.TryGetValue("flush", out var flSet) && flSet.Count > 0 ||
            idLookup.TryGetValue("straight", out var stSet) && stSet.Count > 0;

        Rank topBoardRank = board is { Count: > 0 } ? board.Max(c => c.Rank) : Rank.King;
        bool hasSetKey(string key, short id) => idLookup.TryGetValue(key, out var set) && set.Contains(id);

        foreach (var wc in inputRange.CombosSpan)
        {
            short id = wc.Combo.Id;

            if (hasSetKey("straight_flush", id) ||
                hasSetKey("quads", id) ||
                hasSetKey("full_house", id) ||
                hasSetKey("flush", id) ||
                hasSetKey("straight", id))
            {
                map[id] = HandStrengthBucket.Nuts;
                continue;
            }

            if (hasSetKey("set", id))
            {
                bool bigSet = !hasFullFlushOrStraight || wc.Combo.Card1.Rank >= topBoardRank || wc.Combo.Card1.Rank >= Rank.Queen;
                map[id] = bigSet ? HandStrengthBucket.Nuts : HandStrengthBucket.StrongHand;
                continue;
            }

            if (hasSetKey("two_pair", id))
            {
                map[id] = hasFullFlushOrStraight ? HandStrengthBucket.StrongHand : HandStrengthBucket.Nuts;
                continue;
            }

            if (hasSetKey("trips", id))
            {
                map[id] = HandStrengthBucket.StrongHand;
                continue;
            }

            if (hasSetKey("overpair", id) || hasSetKey("top_pair", id) || hasSetKey("mid_pair", id))
            {
                map[id] = HandStrengthBucket.MediumHand;
                continue;
            }

            // Strong draws take precedence over weak underpairs or A-high air
            if (hasSetKey("combo_draw", id) || hasSetKey("flush_draw", id) || hasSetKey("oesd", id) || hasSetKey("gutshot", id))
            {
                map[id] = HandStrengthBucket.Draw;
                continue;
            }

            if (hasSetKey("underpair", id))
            {
                map[id] = HandStrengthBucket.BluffCatchSdv;
                continue;
            }

            // Remaining High Card: Ace-high holds showdown value (Bluff catch / SDV), K-high or lower -> Trash
            map[id] = wc.Combo.Card1.Rank == Rank.Ace
                ? HandStrengthBucket.BluffCatchSdv
                : HandStrengthBucket.Trash;
        }

        return map;
    }

    /// <summary>
    /// Infers the dominant semantic bucket from an assigned range and/or selected category keys.
    /// </summary>
    public static HandStrengthBucket InferDominantBucket(
        HandRange assignedRange,
        IReadOnlyList<PostflopCategoryResult> allCategories,
        IReadOnlySet<string>? selectedCategoryKeys = null,
        IReadOnlyList<Card>? board = null)
    {
        // Aggregate keys (e.g. river "Double Paire+") are not flop categories: classifying their combos by
        // current flop strength would label future two-pair+ hands as Trash, so name them by key instead.
        bool usesAggregateKeys = selectedCategoryKeys?.Any(k => !allCategories.Any(c => c.Key == k)) == true;
        if (!assignedRange.IsEmpty && !usesAggregateKeys)
        {
            var bucketMap = BuildComboBucketMap(assignedRange, allCategories, board);
            Span<double> weights = stackalloc double[6];
            foreach (var wc in assignedRange.CombosSpan)
            {
                var bucket = bucketMap.TryGetValue(wc.Combo.Id, out var b) ? b : HandStrengthBucket.Trash;
                weights[(int)bucket] += wc.Weight;
            }

            int bestIdx = 0;
            double bestWeight = -1.0;
            for (int i = 0; i < 6; i++)
            {
                if (weights[i] > bestWeight)
                {
                    bestWeight = weights[i];
                    bestIdx = i;
                }
            }

            return (HandStrengthBucket)bestIdx;
        }

        if (selectedCategoryKeys is { Count: > 0 })
        {
            var catByKey = allCategories.ToDictionary(c => c.Key, StringComparer.Ordinal);
            bool hasFullFlushOrStraight =
                (catByKey.TryGetValue("straight_flush", out var sfCat) && sfCat.MatchingCombos.Count > 0) ||
                (catByKey.TryGetValue("quads", out var qCat) && qCat.MatchingCombos.Count > 0) ||
                (catByKey.TryGetValue("full_house", out var fhCat) && fhCat.MatchingCombos.Count > 0) ||
                (catByKey.TryGetValue("flush", out var flCat) && flCat.MatchingCombos.Count > 0) ||
                (catByKey.TryGetValue("straight", out var stCat) && stCat.MatchingCombos.Count > 0);

            Span<double> weights = stackalloc double[6];
            foreach (var key in selectedCategoryKeys)
            {
                var bucket = !hasFullFlushOrStraight && key is "two_pair" or "set"
                    ? HandStrengthBucket.Nuts
                    : ClassifyCategoryKey(key);
                double w = catByKey.TryGetValue(key, out var cat) ? Math.Max(1.0, cat.Percentage) : 1.0;
                weights[(int)bucket] += w;
            }

            int bestIdx = 0;
            double bestWeight = -1.0;
            for (int i = 0; i < 6; i++)
            {
                if (weights[i] > bestWeight)
                {
                    bestWeight = weights[i];
                    bestIdx = i;
                }
            }

            return (HandStrengthBucket)bestIdx;
        }

        return HandStrengthBucket.Trash;
    }
}
