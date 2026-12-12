using PokEV.Engine.Cards;
using PokEV.Engine.Combos;

namespace PokEV.Engine.Evaluation;

public sealed record VillainReactionResult(
    HandRange ContinuingRange,
    double InputWeight,
    double FoldWeight,
    double CallWeight,
    double RaiseWeight)
{
    public double FoldPercent => InputWeight > 0 ? FoldWeight / InputWeight * 100.0 : 0.0;
    public double RaisePercent => InputWeight > 0 ? RaiseWeight / InputWeight * 100.0 : 0.0;
    public double ContinuePercent => InputWeight > 0 ? CallWeight / InputWeight * 100.0 : 0.0;
}

/// <summary>
/// Reaction chain between streets: facing Hero's bet, each villain combo folds, calls or raises according to its
/// strength bucket and the profile. Only the calling part reaches the next street, so hands that would have folded
/// or raised earlier are removed from villain's range automatically.
/// </summary>
public static class VillainReactionFilter
{
    public static VillainReactionResult Apply(
        HandRange villainRange,
        IReadOnlyList<PostflopCategoryResult> streetCategories,
        IReadOnlyList<Card> board,
        VillainProfilePreset profile,
        double betPctPot,
        bool? villainInPosition = null)
    {
        ArgumentNullException.ThrowIfNull(villainRange);
        ArgumentNullException.ThrowIfNull(profile);
        double total = villainRange.TotalWeight;

        // Hero checked: nothing is filtered (villain's betting range is not modelled).
        if (betPctPot <= 0.0)
        {
            return new VillainReactionResult(villainRange, total, 0.0, total, 0.0);
        }

        var buckets = HandStrengthClassifier.BuildComboBucketMap(villainRange, streetCategories, board);
        var kept = new List<WeightedCombo>(villainRange.Count);
        double fold = 0.0, call = 0.0, raise = 0.0;
        foreach (var wc in villainRange.CombosSpan)
        {
            var bucket = buckets.TryGetValue(wc.Combo.Id, out var b) ? b : HandStrengthBucket.Trash;
            var (f, c, r) = VillainProfileModel.GetResponse(profile, bucket, isUnassigned: false, villainInPosition).At(betPctPot);
            fold += wc.Weight * f;
            raise += wc.Weight * r;
            double w = wc.Weight * c;
            call += w;
            if (w > 1e-9) kept.Add(new WeightedCombo(wc.Combo, w));
        }

        return new VillainReactionResult(HandRange.FromCombos(kept), total, fold, call, raise);
    }
}
