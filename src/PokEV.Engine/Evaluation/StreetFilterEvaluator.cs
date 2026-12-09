using PokEV.Engine.Combos;

namespace PokEV.Engine.Evaluation;

public sealed record ColorFilterDefinition(
    int Index,
    string Name,
    IReadOnlySet<string> SelectedCategoryKeys,
    IReadOnlySet<short> ManualIncludedComboIds,
    IReadOnlySet<short> ManualExcludedComboIds,
    bool IsReversed)
{
    public bool HasSelections =>
        SelectedCategoryKeys.Count > 0 ||
        ManualIncludedComboIds.Count > 0 ||
        ManualExcludedComboIds.Count > 0 ||
        IsReversed;
}

public sealed record ColorFilterEvaluation(
    int Index,
    string Name,
    HandRange AssignedRange,
    int AssignedComboCount,
    double AssignedWeight,
    double AssignedPercentage);

public sealed record StreetFilterResult(
    HandRange InputRange,
    HandRange RetainedUnionRange,
    bool HasActiveFilters,
    IReadOnlyList<ColorFilterEvaluation> Filters,
    HandRange UnassignedRange,
    double UnassignedPercentage,
    IReadOnlyDictionary<short, int> ComboToFilterIndex);

/// <summary>
/// Flopzilla-style 5-color per-street filter evaluator supporting category selections,
/// manual matrix combo overrides, per-filter Reverse inversion, and strict Flop -> Turn -> River continuity.
/// </summary>
public static class StreetFilterEvaluator
{
    public static StreetFilterResult Evaluate(
        HandRange inputRange,
        IReadOnlyList<PostflopCategoryResult> streetCategories,
        IReadOnlyList<ColorFilterDefinition> filters)
    {
        ArgumentNullException.ThrowIfNull(inputRange);
        ArgumentNullException.ThrowIfNull(streetCategories);
        ArgumentNullException.ThrowIfNull(filters);

        if (inputRange.IsEmpty)
        {
            var emptyEvals = filters
                .Select(f => new ColorFilterEvaluation(f.Index, f.Name, HandRange.Empty, 0, 0.0, 0.0))
                .ToList();
            return new StreetFilterResult(
                inputRange,
                HandRange.Empty,
                HasActiveFilters: filters.Any(f => f.HasSelections),
                emptyEvals,
                HandRange.Empty,
                UnassignedPercentage: 0.0,
                new Dictionary<short, int>());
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

        bool anyFilterActive = filters.Any(f => f.HasSelections);
        var perFilterMatched = new HashSet<short>[filters.Count];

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

                bool rawSelected = (inCategory || f.ManualIncludedComboIds.Contains(id))
                                   && !f.ManualExcludedComboIds.Contains(id);

                bool finalSelected = f.IsReversed ? !rawSelected : rawSelected;
                if (finalSelected)
                {
                    matched.Add(id);
                }
            }

            perFilterMatched[i] = matched;
        }

        // Partition inputRange disjointly across filters [0..4] + Unassigned (Gray) so Pie Chart sums strictly to 100%
        var comboToFilter = new Dictionary<short, int>(inputRange.Count);
        var perFilterCombos = new List<WeightedCombo>[filters.Count];
        for (int i = 0; i < filters.Count; i++) perFilterCombos[i] = [];

        var unassignedCombos = new List<WeightedCombo>();
        var retainedCombos = new List<WeightedCombo>();

        foreach (var wc in inputRange.CombosSpan)
        {
            short id = wc.Combo.Id;
            int ownerIdx = -1;
            for (int fIdx = 0; fIdx < filters.Count; fIdx++)
            {
                if (perFilterMatched[fIdx].Contains(id))
                {
                    ownerIdx = fIdx;
                    break;
                }
            }

            if (ownerIdx >= 0)
            {
                comboToFilter[id] = ownerIdx;
                perFilterCombos[ownerIdx].Add(wc);
                retainedCombos.Add(wc);
            }
            else
            {
                unassignedCombos.Add(wc);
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
                pct));
        }

        var unassignedRange = HandRange.FromCombos(unassignedCombos);
        double unassignedPct = totalWeight > 0
            ? PercentageFormatter.ClampPercent(unassignedRange.TotalWeight / totalWeight * 100.0)
            : 0.0;

        // If no filter is active on this street, all combos flow forward to the next street
        var retainedUnion = anyFilterActive
            ? HandRange.FromCombos(retainedCombos)
            : inputRange;

        return new StreetFilterResult(
            inputRange,
            retainedUnion,
            anyFilterActive,
            evaluations,
            unassignedRange,
            unassignedPct,
            comboToFilter);
    }
}
