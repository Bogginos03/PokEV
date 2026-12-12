using PokEV.Engine.Combos;

namespace PokEV.Engine.Evaluation;

public enum FilterPassMode
{
    OnlyFiltered = 0,
    OutsideFilters = 1
}

public sealed record ColorFilterDefinition(
    int Index,
    string Name,
    IReadOnlySet<string> SelectedCategoryKeys,
    IReadOnlySet<short> ManualIncludedComboIds,
    IReadOnlySet<short> ManualExcludedComboIds,
    bool IsReversed,
    double WeightPercent = 100.0,
    bool IsEnabled = true,
    int PriorityOrder = int.MaxValue,
    IReadOnlyDictionary<string, double>? CategoryWeightPercents = null)
{
    public bool HasSelections =>
        IsEnabled &&
        (SelectedCategoryKeys.Count > 0 ||
         ManualIncludedComboIds.Count > 0 ||
         ManualExcludedComboIds.Count > 0 ||
         IsReversed);
}

public sealed record ColorFilterEvaluation(
    int Index,
    string Name,
    HandRange AssignedRange,
    int AssignedComboCount,
    double AssignedWeight,
    double AssignedPercentage,
    double FilterWeightPercent = 100.0,
    bool IsEnabled = true);

public sealed record StreetFilterResult(
    HandRange InputRange,
    HandRange RetainedUnionRange,
    bool HasActiveFilters,
    IReadOnlyList<ColorFilterEvaluation> Filters,
    HandRange UnassignedRange,
    double UnassignedPercentage,
    IReadOnlyDictionary<short, int> ComboToFilterIndex,
    FilterPassMode PassMode = FilterPassMode.OnlyFiltered);

/// <summary>
/// Flopzilla-style 5-color per-street filter evaluator supporting category selections,
/// manual matrix combo overrides, per-filter frequency multipliers, active/inactive states,
/// per-filter Reverse inversion, include/exclude pass-through mode, and strict Flop -> Turn -> River continuity.
/// </summary>
public static class StreetFilterEvaluator
{
    public static StreetFilterResult Evaluate(
        HandRange inputRange,
        IReadOnlyList<PostflopCategoryResult> streetCategories,
        IReadOnlyList<ColorFilterDefinition> filters,
        FilterPassMode passMode = FilterPassMode.OnlyFiltered)
    {
        ArgumentNullException.ThrowIfNull(inputRange);
        ArgumentNullException.ThrowIfNull(streetCategories);
        ArgumentNullException.ThrowIfNull(filters);

        bool anyFilterActive = filters.Any(f => f.HasSelections);

        if (inputRange.IsEmpty)
        {
            var emptyEvals = filters
                .Select(f => new ColorFilterEvaluation(
                    f.Index,
                    f.Name,
                    HandRange.Empty,
                    0,
                    0.0,
                    0.0,
                    f.WeightPercent,
                    f.IsEnabled))
                .ToList();
            return new StreetFilterResult(
                inputRange,
                HandRange.Empty,
                HasActiveFilters: anyFilterActive,
                emptyEvals,
                HandRange.Empty,
                UnassignedPercentage: 0.0,
                new Dictionary<short, int>(),
                passMode);
        }

        var categoryCombos = new Dictionary<string, HashSet<short>>(streetCategories.Count, StringComparer.Ordinal);
        foreach (var cat in streetCategories)
        {
            var set = new HashSet<short>(cat.MatchingCombos.Count);
            foreach (var c in cat.MatchingCombos)
            {
                set.Add(c.Id);
            }
            categoryCombos[cat.Key] = set;
        }

        var perFilterMatched = new HashSet<short>[filters.Count];
        var perFilterCategoryFactor = new Dictionary<short, double>?[filters.Count];
        for (int i = 0; i < filters.Count; i++)
        {
            var f = filters[i];
            var matched = new HashSet<short>();

            foreach (var wc in inputRange.CombosSpan)
            {
                short id = wc.Combo.Id;
                bool inCategory = false;
                foreach (var key in f.SelectedCategoryKeys)
                {
                    if (categoryCombos.TryGetValue(key, out var set) && set.Contains(id))
                    {
                        inCategory = true;
                        break;
                    }
                }

                bool rawSelected = f.IsReversed
                    ? ((inCategory || f.ManualIncludedComboIds.Contains(id)) && !f.ManualExcludedComboIds.Contains(id))
                    : (inCategory || (f.ManualIncludedComboIds.Contains(id) && !f.ManualExcludedComboIds.Contains(id)));

                bool finalSelected = f.IsReversed ? !rawSelected : rawSelected;
                if (finalSelected)
                {
                    matched.Add(id);
                }
            }

            perFilterMatched[i] = matched;

            // Per-category frequency (set from an isolated category): a combo takes the highest weight among its selected categories.
            if (f.CategoryWeightPercents is { Count: > 0 } cw && !f.IsReversed)
            {
                var factors = new Dictionary<short, double>();
                foreach (var id in matched)
                {
                    double best = -1.0;
                    foreach (var key in f.SelectedCategoryKeys)
                    {
                        if (categoryCombos.TryGetValue(key, out var set) && set.Contains(id))
                        {
                            best = Math.Max(best, cw.TryGetValue(key, out var w) ? Math.Clamp(w / 100.0, 0.0, 1.0) : 1.0);
                        }
                    }
                    if (best >= 0.0 && best < 1.0) factors[id] = best;
                }
                perFilterCategoryFactor[i] = factors;
            }
        }

        // Order filters by user selection priority (earlier claimed filters keep strict priority over newer ones)
        var orderedIndices = filters
            .Select((f, idx) => (Pos: idx, Order: f.PriorityOrder == int.MaxValue ? f.Index : f.PriorityOrder, f.Index))
            .OrderBy(x => x.Order)
            .ThenBy(x => x.Index)
            .Select(x => x.Pos)
            .ToArray();

        // Partition each combo's weight across all filters with selections [0..4] + Unassigned.
        // Inactive filters (!IsEnabled) remain visible in stats/matrix/pie chart, while their weight can pass through in OutsideFilters.
        var comboToFilter = new Dictionary<short, int>(inputRange.Count);
        var perFilterCombos = new List<WeightedCombo>[filters.Count];
        for (int i = 0; i < filters.Count; i++) perFilterCombos[i] = [];

        var unassignedCombos = new List<WeightedCombo>();
        var activeRetainedCombos = new List<WeightedCombo>();
        var outsidePassCombos = new List<WeightedCombo>();

        foreach (var wc in inputRange.CombosSpan)
        {
            short id = wc.Combo.Id;
            double remainingW = wc.Weight;
            double activeTaken = 0.0;
            double inactiveTaken = 0.0;
            int dominantOwner = -1;
            double dominantTaken = 0.0;

            for (int ordPos = 0; ordPos < orderedIndices.Length; ordPos++)
            {
                if (remainingW <= 1e-9) break;
                int fIdx = orderedIndices[ordPos];
                var f = filters[fIdx];
                if (!perFilterMatched[fIdx].Contains(id)) continue;

                double filterFactor = Math.Clamp(f.WeightPercent / 100.0, 0.0, 1.0);
                if (perFilterCategoryFactor[fIdx]?.TryGetValue(id, out var catFactor) == true) filterFactor *= catFactor;
                double taken = remainingW * filterFactor;
                if (taken <= 1e-9) continue;

                perFilterCombos[fIdx].Add(new WeightedCombo(wc.Combo, taken));
                if (f.IsEnabled)
                {
                    activeTaken += taken;
                }
                else
                {
                    inactiveTaken += taken;
                }

                remainingW -= taken;
                if (taken > dominantTaken)
                {
                    dominantTaken = taken;
                    dominantOwner = fIdx;
                }
            }

            if (dominantOwner >= 0)
            {
                comboToFilter[id] = dominantOwner;
            }

            if (activeTaken > 1e-9)
            {
                activeRetainedCombos.Add(new WeightedCombo(wc.Combo, activeTaken));
            }

            double outsideW = remainingW + inactiveTaken;
            if (outsideW > 1e-9)
            {
                outsidePassCombos.Add(new WeightedCombo(wc.Combo, outsideW));
            }

            if (remainingW > 1e-9)
            {
                unassignedCombos.Add(new WeightedCombo(wc.Combo, remainingW));
            }
        }

        double totalWeight = inputRange.TotalWeight;
        var evaluations = new List<ColorFilterEvaluation>(filters.Count);
        for (int i = 0; i < filters.Count; i++)
        {
            var range = HandRange.FromCombos(perFilterCombos[i]);
            double pct = totalWeight > 0 ? PercentageFormatter.ClampPercent(range.TotalWeight / totalWeight * 100.0) : 0.0;
            evaluations.Add(new ColorFilterEvaluation(
                filters[i].Index,
                filters[i].Name,
                range,
                range.Count,
                range.TotalWeight,
                pct,
                filters[i].WeightPercent,
                filters[i].IsEnabled));
        }

        var unassignedRange = HandRange.FromCombos(unassignedCombos);
        double unassignedPct = totalWeight > 0
            ? PercentageFormatter.ClampPercent(unassignedRange.TotalWeight / totalWeight * 100.0)
            : 0.0;

        bool anyEnabledWithSelections = filters.Any(f => f.IsEnabled && f.HasSelections);
        HandRange retainedUnion = !anyFilterActive
            ? inputRange
            : (passMode == FilterPassMode.OutsideFilters
                ? HandRange.FromCombos(outsidePassCombos)
                : (anyEnabledWithSelections ? HandRange.FromCombos(activeRetainedCombos) : HandRange.Empty));

        return new StreetFilterResult(
            inputRange,
            retainedUnion,
            anyFilterActive,
            evaluations,
            unassignedRange,
            unassignedPct,
            comboToFilter,
            passMode);
    }
}
