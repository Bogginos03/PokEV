using System.Numerics;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;

namespace PokEV.Engine.Evaluation;

/// <summary>
/// Aggregated Flop-E analysis across all flops matching a board texture category.
/// </summary>
public sealed record BoardTextureAnalysisResult(
    BoardPreset Preset,
    int TotalTextureFlops,
    int ValidFlopsEvaluated,
    int OriginalCombos,
    double OriginalWeight,
    double AverageAvailableCombos,
    double AverageAvailableWeight,
    double AverageBlockedPercentage,
    RangeDnaSummary RangeDna,
    IReadOnlyList<PostflopCategoryResult> MadeHands,
    IReadOnlyList<PostflopCategoryResult> Draws,
    IReadOnlyDictionary<string, IReadOnlyList<WeightedCombo>> CategoryOverlays);

/// <summary>
/// Computes exact aggregated postflop frequencies across every 3-card flop matching a BoardPreset.
/// </summary>
public static class BoardTextureAnalyzer
{
    public static BoardTextureAnalysisResult Analyze(
        HandRange range,
        BoardPreset preset,
        IReadOnlyList<Card>? deadCards = null)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(preset);

        var deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards) : CardMask.Empty;
        var filtered = range.ApplyCardRemoval(deadMask);
        var allFlops = PresetBoards.GetMatchingFlops(preset.Id);

        var validFlops = new List<FlopTriplet>(allFlops.Count);
        ulong deadBits = deadMask.Bits;
        for (int i = 0; i < allFlops.Count; i++)
        {
            if ((allFlops[i].Mask & deadBits) == 0)
            {
                validFlops.Add(allFlops[i]);
            }
        }

        int madeCount = PostflopAnalyzer.MadeDefinitions.Length;
        int drawCount = PostflopAnalyzer.DrawDefinitions.Length;
        int totalCategories = madeCount + drawCount;

        if (filtered.IsEmpty || validFlops.Count == 0)
        {
            return BuildEmptyResult(preset, allFlops.Count, range.Count, range.TotalWeight);
        }

        var combos = filtered.CombosSpan.ToArray();
        int comboCount = combos.Length;

        var madeWeights = new double[madeCount];
        var drawWeights = new double[drawCount];
        var dnaWeights = new double[4]; // Strong, Medium, PureDraws, Air
        var comboTotalWeights = new double[comboCount];
        var catComboWeights = new double[totalCategories * comboCount];

        double totalPairWeight = 0.0;
        long totalValidComboInstances = 0;
        int validFlopsWithCombos = 0;
        object mergeLock = new();

        Parallel.For(
            0,
            validFlops.Count,
            () => (
                Made: new double[madeCount],
                Draw: new double[drawCount],
                Dna: new double[4],
                ComboTot: new double[comboCount],
                CatCombo: new double[totalCategories * comboCount],
                PairWeight: 0.0,
                ComboInstances: 0L,
                FlopsUsed: 0),
            (fIdx, _, local) =>
            {
                var flop = validFlops[fIdx];
                ulong flopMask = flop.Mask;

                Span<int> boardRankCounts = stackalloc int[Card.RankCount];
                Span<int> boardSuitCounts = stackalloc int[Card.SuitCount];

                int r0 = flop.C0 >> 2, r1 = flop.C1 >> 2, r2 = flop.C2 >> 2;
                boardRankCounts[r0]++;
                boardRankCounts[r1]++;
                boardRankCounts[r2]++;
                boardSuitCounts[flop.C0 & 3]++;
                boardSuitCounts[flop.C1 & 3]++;
                boardSuitCounts[flop.C2 & 3]++;

                uint boardRankMask = (1u << r0) | (1u << r1) | (1u << r2);

                // Sort the 3 ranks descending to identify top & second distinct ranks
                int d0 = r0, d1 = r1, d2 = r2;
                if (d0 < d1) (d0, d1) = (d1, d0);
                if (d1 < d2) (d1, d2) = (d2, d1);
                if (d0 < d1) (d0, d1) = (d1, d0);

                Rank topRank = (Rank)d0;
                Rank? secondRank = d1 != d0 ? (Rank)d1 : (d2 != d0 ? (Rank)d2 : null);

                bool anyComboOnFlop = false;
                for (int cIdx = 0; cIdx < comboCount; cIdx++)
                {
                    var wc = combos[cIdx];
                    if ((wc.RawMask & flopMask) != 0)
                    {
                        continue;
                    }

                    anyComboOnFlop = true;
                    double w = wc.Weight;
                    var combo = wc.Combo;

                    int score = HandEvaluator.EvaluateMaskUnchecked(wc.RawMask | flopMask);
                    var cat = (HandCategory)(score >> HandEvaluation.CategoryShift);
                    int madeIdx = PostflopAnalyzer.ClassifyMadeHand(cat, combo, boardRankCounts, topRank, secondRank);
                    var drawFlags = PostflopAnalyzer.ClassifyDrawFlags(cat, combo, 3, boardRankMask, boardSuitCounts, topRank);

                    local.PairWeight += w;
                    local.ComboInstances++;
                    local.ComboTot[cIdx] += w;

                    local.Made[madeIdx] += w;
                    local.CatCombo[madeIdx * comboCount + cIdx] += w;

                    if (drawFlags.FlushDraw)
                    {
                        local.Draw[0] += w;
                        local.CatCombo[(madeCount + 0) * comboCount + cIdx] += w;
                    }

                    if (drawFlags.Oesd)
                    {
                        local.Draw[1] += w;
                        local.CatCombo[(madeCount + 1) * comboCount + cIdx] += w;
                    }

                    if (drawFlags.Gutshot)
                    {
                        local.Draw[2] += w;
                        local.CatCombo[(madeCount + 2) * comboCount + cIdx] += w;
                    }

                    if (drawFlags.ComboDraw)
                    {
                        local.Draw[3] += w;
                        local.CatCombo[(madeCount + 3) * comboCount + cIdx] += w;
                    }

                    if (drawFlags.BackdoorFd)
                    {
                        local.Draw[4] += w;
                        local.CatCombo[(madeCount + 4) * comboCount + cIdx] += w;
                    }

                    if (drawFlags.Overcards)
                    {
                        local.Draw[5] += w;
                        local.CatCombo[(madeCount + 5) * comboCount + cIdx] += w;
                    }

                    if (madeIdx <= 6) local.Dna[0] += w;
                    else if (madeIdx <= 11) local.Dna[1] += w;
                    else if (drawFlags.HasRealDraw) local.Dna[2] += w;
                    else local.Dna[3] += w;
                }

                if (anyComboOnFlop)
                {
                    local.FlopsUsed++;
                }

                return local;
            },
            local =>
            {
                lock (mergeLock)
                {
                    totalPairWeight += local.PairWeight;
                    totalValidComboInstances += local.ComboInstances;
                    validFlopsWithCombos += local.FlopsUsed;
                    for (int i = 0; i < madeCount; i++) madeWeights[i] += local.Made[i];
                    for (int i = 0; i < drawCount; i++) drawWeights[i] += local.Draw[i];
                    for (int i = 0; i < 4; i++) dnaWeights[i] += local.Dna[i];
                    for (int c = 0; c < comboCount; c++) comboTotalWeights[c] += local.ComboTot[c];
                    for (int k = 0; k < catComboWeights.Length; k++) catComboWeights[k] += local.CatCombo[k];
                }
            });

        if (validFlopsWithCombos == 0 || totalPairWeight <= 0.0)
        {
            return BuildEmptyResult(preset, allFlops.Count, range.Count, range.TotalWeight);
        }

        double Pct(double w) => PercentageFormatter.ClampPercent((w / totalPairWeight) * 100.0);

        double avgAvailCombos = (double)totalValidComboInstances / validFlopsWithCombos;
        double avgAvailWeight = totalPairWeight / validFlopsWithCombos;
        double avgBlockedPct = range.TotalWeight > 0
            ? PercentageFormatter.ClampPercent((range.TotalWeight - avgAvailWeight) / range.TotalWeight * 100.0)
            : 0.0;

        var dna = new RangeDnaSummary(
            Pct(dnaWeights[0]), dnaWeights[0] / validFlopsWithCombos,
            Pct(dnaWeights[1]), dnaWeights[1] / validFlopsWithCombos,
            Pct(dnaWeights[2]), dnaWeights[2] / validFlopsWithCombos,
            Pct(dnaWeights[3]), dnaWeights[3] / validFlopsWithCombos);

        var overlays = new Dictionary<string, IReadOnlyList<WeightedCombo>>(totalCategories, StringComparer.Ordinal);

        var madeResults = new List<PostflopCategoryResult>(madeCount);
        for (int i = 0; i < madeCount; i++)
        {
            var def = PostflopAnalyzer.MadeDefinitions[i];
            var (matching, weightedOverlay) = BuildCategoryCombos(i, combos, comboTotalWeights, catComboWeights);
            overlays[def.Key] = weightedOverlay;
            madeResults.Add(new PostflopCategoryResult(
                def.Key,
                def.Label,
                def.Tooltip,
                def.Color,
                matching.Count,
                madeWeights[i] / validFlopsWithCombos,
                Pct(madeWeights[i]),
                matching));
        }

        var drawResults = new List<PostflopCategoryResult>(drawCount);
        for (int i = 0; i < drawCount; i++)
        {
            var def = PostflopAnalyzer.DrawDefinitions[i];
            var (matching, weightedOverlay) = BuildCategoryCombos(madeCount + i, combos, comboTotalWeights, catComboWeights);
            overlays[def.Key] = weightedOverlay;
            drawResults.Add(new PostflopCategoryResult(
                def.Key,
                def.Label,
                def.Tooltip,
                def.Color,
                matching.Count,
                drawWeights[i] / validFlopsWithCombos,
                Pct(drawWeights[i]),
                matching));
        }

        return new BoardTextureAnalysisResult(
            Preset: preset,
            TotalTextureFlops: allFlops.Count,
            ValidFlopsEvaluated: validFlopsWithCombos,
            OriginalCombos: range.Count,
            OriginalWeight: range.TotalWeight,
            AverageAvailableCombos: avgAvailCombos,
            AverageAvailableWeight: avgAvailWeight,
            AverageBlockedPercentage: avgBlockedPct,
            RangeDna: dna,
            MadeHands: madeResults,
            Draws: drawResults,
            CategoryOverlays: overlays);
    }

    public static IReadOnlyList<PreflopStatItem> AnalyzeRiverProjections(
        HandRange range,
        BoardPreset preset,
        IReadOnlyList<Card>? deadCards = null,
        int samples = 25_000,
        ulong seed = 0x517CC1B727220A95UL)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(preset);

        var deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards) : CardMask.Empty;
        var filtered = range.ApplyCardRemoval(deadMask);
        var allFlops = PresetBoards.GetMatchingFlops(preset.Id);

        ulong deadBits = deadMask.Bits;
        var validFlops = new List<FlopTriplet>(allFlops.Count);
        for (int i = 0; i < allFlops.Count; i++)
        {
            if ((allFlops[i].Mask & deadBits) == 0)
            {
                validFlops.Add(allFlops[i]);
            }
        }

        if (filtered.IsEmpty || validFlops.Count == 0)
        {
            return PostflopAnalyzer.BuildRiverProjectionItems(0, 0, 0, 0, 0, 0, 0, 0, 0, 0.0);
        }

        var combos = filtered.CombosSpan.ToArray();
        var cumWeights = new double[combos.Length];
        double totalWeightSum = 0.0;
        for (int i = 0; i < combos.Length; i++)
        {
            totalWeightSum += combos[i].Weight;
            cumWeights[i] = totalWeightSum;
        }

        int[] availDeck = new int[Card.DeckSize];
        int baseLen = 0;
        ulong availBase = (~deadBits) & CardMask.AllCardsBits;
        while (availBase != 0)
        {
            int idx = BitOperations.TrailingZeroCount(availBase);
            availDeck[baseLen++] = idx;
            availBase &= availBase - 1;
        }

        int workerCount = Math.Min(Environment.ProcessorCount, samples);
        double totalW = 0, one = 0, top = 0, two = 0, trips = 0, str = 0, fl = 0, full = 0, quads = 0, sf = 0;
        object mergeLock = new();

        Parallel.For(0, workerCount, wIdx =>
        {
            int start = (int)((long)wIdx * samples / workerCount);
            int end = (int)((long)(wIdx + 1) * samples / workerCount);
            int count = end - start;
            if (count <= 0) return;

            var rng = new Random(HashCode.Combine(seed, wIdx));
            double lTot = 0, lOne = 0, lTop = 0, lTwo = 0, lTrips = 0, lStr = 0, lFl = 0, lFull = 0, lQuads = 0, lSf = 0;

            for (int s = 0; s < count; s++)
            {
                FlopTriplet flop;
                Combo combo;
                int attempts = 0;
                while (true)
                {
                    flop = validFlops[rng.Next(validFlops.Count)];
                    double target = rng.NextDouble() * totalWeightSum;
                    int idx = Array.BinarySearch(cumWeights, target);
                    if (idx < 0) idx = ~idx;
                    if (idx >= combos.Length) idx = combos.Length - 1;
                    combo = combos[idx].Combo;
                    if ((combo.RawMask & flop.Mask) == 0 || ++attempts >= 32)
                    {
                        break;
                    }
                }

                if ((combo.RawMask & flop.Mask) != 0) continue;

                ulong forbidden = combo.RawMask | flop.Mask;
                int c3;
                do { c3 = availDeck[rng.Next(baseLen)]; } while ((forbidden & (1UL << c3)) != 0);
                forbidden |= 1UL << c3;

                int c4;
                do { c4 = availDeck[rng.Next(baseLen)]; } while ((forbidden & (1UL << c4)) != 0);

                int topRank = Math.Max(
                    Math.Max(flop.C0 >> 2, Math.Max(flop.C1 >> 2, flop.C2 >> 2)),
                    Math.Max(c3 >> 2, c4 >> 2));

                PostflopAnalyzer.AccumulateRiverSample(
                    combo,
                    flop.Mask | (1UL << c3) | (1UL << c4),
                    topRank,
                    1.0,
                    ref lTot, ref lOne, ref lTop, ref lTwo, ref lTrips, ref lStr, ref lFl, ref lFull, ref lQuads, ref lSf);
            }

            lock (mergeLock)
            {
                totalW += lTot;
                one += lOne; top += lTop; two += lTwo; trips += lTrips;
                str += lStr; fl += lFl; full += lFull; quads += lQuads; sf += lSf;
            }
        });

        double Pct(double v) => totalW > 0 ? v / totalW * 100.0 : 0.0;
        return PostflopAnalyzer.BuildRiverProjectionItems(
            Pct(one), Pct(top), Pct(two), Pct(trips), Pct(str), Pct(fl), Pct(full), Pct(quads), Pct(sf), filtered.TotalWeight);
    }

    private static (List<Combo> Matching, WeightedCombo[] Overlay) BuildCategoryCombos(
        int categoryIndex,
        WeightedCombo[] combos,
        double[] comboTotalWeights,
        double[] catComboWeights)
    {
        int comboCount = combos.Length;
        int offset = categoryIndex * comboCount;
        var matching = new List<Combo>();
        var overlay = new List<WeightedCombo>();

        for (int cIdx = 0; cIdx < comboCount; cIdx++)
        {
            double hitW = catComboWeights[offset + cIdx];
            double totW = comboTotalWeights[cIdx];
            if (hitW > 0.0 && totW > 0.0)
            {
                var wc = combos[cIdx];
                matching.Add(wc.Combo);
                double freq = Math.Clamp(wc.Weight * (hitW / totW), 0.0, 1.0);
                if (freq > 1e-6)
                {
                    overlay.Add(new WeightedCombo(wc.Combo, freq));
                }
            }
        }

        return (matching, [.. overlay]);
    }

    private static BoardTextureAnalysisResult BuildEmptyResult(
        BoardPreset preset,
        int totalTextureFlops,
        int origCombos,
        double origWeight)
    {
        var dna = new RangeDnaSummary(0, 0, 0, 0, 0, 0, 0, 0);
        var made = PostflopAnalyzer.MadeDefinitions
            .Select(d => new PostflopCategoryResult(d.Key, d.Label, d.Tooltip, d.Color, 0, 0.0, 0.0, []))
            .ToList();
        var draws = PostflopAnalyzer.DrawDefinitions
            .Select(d => new PostflopCategoryResult(d.Key, d.Label, d.Tooltip, d.Color, 0, 0.0, 0.0, []))
            .ToList();
        var overlays = new Dictionary<string, IReadOnlyList<WeightedCombo>>(StringComparer.Ordinal);

        return new BoardTextureAnalysisResult(
            preset, totalTextureFlops, 0, origCombos, origWeight, 0.0, 0.0, 0.0, dna, made, draws, overlays);
    }
}
