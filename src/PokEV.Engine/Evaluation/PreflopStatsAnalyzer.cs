using System.Numerics;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Ranges;

namespace PokEV.Engine.Evaluation;

/// <summary>
/// Single statistic row for Flop-E empty-board global flop hit & river projection analysis.
/// </summary>
public sealed record PreflopStatItem(
    string Key,
    string Label,
    string Tooltip,
    string AccentColorHex,
    double Percentage,
    double WeightedCombos = 0.0);

/// <summary>
/// Result of Flop-E Case A (empty board): Flopzilla-style flop made hands &amp; draws,
/// river improvement projections, and average showdown equity vs random.
/// </summary>
public sealed record PreflopStatsResult(
    int OriginalCombos,
    int AvailableCombos,
    double AvailableWeight,
    bool IsExactFlop,
    double GlobalFlopHitPct,
    double AverageShowdownEquityVsRandomPct,
    IReadOnlyList<PreflopStatItem> FlopFrequencies,
    IReadOnlyList<PreflopStatItem> RiverProjections,
    IReadOnlyList<PostflopCategoryResult> FlopMadeHands,
    IReadOnlyList<PostflopCategoryResult> FlopDraws,
    RangeDnaSummary RangeDna);

/// <summary>
/// Computes preflop statistical hit frequencies on unknown flops (with strict card-removal blockers)
/// and Monte Carlo river/showdown projections up to the river.
/// </summary>
public static class PreflopStatsAnalyzer
{
    private const uint WheelMask = 0b1_0000_0000_1111u;
    private static readonly uint[] StraightWindows = BuildStraightWindows();

    public static PreflopStatsResult Analyze(
        HandRange range,
        IReadOnlyList<Card>? deadCards = null,
        int riverProjectionSamples = 50_000,
        ulong? seed = null)
    {
        ArgumentNullException.ThrowIfNull(range);

        var deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards) : CardMask.Empty;
        var filtered = range.ApplyCardRemoval(deadMask);

        if (filtered.IsEmpty)
        {
            throw new ArgumentException("No valid combinations remain after dead card removal.", nameof(range));
        }

        // 1. Flop Hit Frequencies (exact over all C(50-|dead|, 3) flops when <= 5 combos, MC otherwise)
        int remainingDeckCount = Card.DeckSize - deadMask.Count - 2;
        if (remainingDeckCount < 7)
        {
            throw new ArgumentException("Not enough remaining cards in the deck for preflop/river analysis.", nameof(deadCards));
        }

        long flopsPerCombo = Binomial(remainingDeckCount, 3);
        bool useExactFlop = filtered.Count * flopsPerCombo <= 100_000;

        var flopMetrics = useExactFlop
            ? ComputeExactFlopMetrics(filtered, deadMask.Bits)
            : ComputeMonteCarloFlopMetrics(filtered, deadMask.Bits, 60_000, seed ?? 0x517CC1B727220A95UL);

        // 2. River Improvement Projections & Average Showdown Equity vs Random (50-card remaining deck)
        var riverMetrics = ComputeRiverProjectionsAndEquity(
            filtered,
            deadMask.Bits,
            riverProjectionSamples,
            seed ?? 0x9E3779B97F4A7C15UL);

        var flopItems = new List<PreflopStatItem>
        {
            new("top_pair_plus", "Top Paire+", "Top paire ou mieux au flop (inclut Overpair, Double Paire, Brelan+).", "#2563EB", flopMetrics.TopPairPlusPct),
            new("any_pair", "Paire faite (toute paire+)", "Touche une paire ou mieux au flop (ou pocket paire conservée).", "#0284C7", flopMetrics.AnyPairPlusPct),
            new("two_pair_plus", "Double Paire / Brelan+", "Touche Double Paire, Brelan, Quinte, Couleur, Full ou Carré au flop.", "#9333EA", flopMetrics.TwoPairPlusPct),
            new("flush_draw", "Tirage Couleur (Flush Draw)", "4 cartes de la même couleur au flop (ou couleur faite).", "#0D9488", flopMetrics.FlushDrawPct),
            new("straight_draw", "Tirage Quinte (OESD / GS)", "Tirage quinte bilatéral (8 outs) ou ventrale (4 outs) au flop.", "#D97706", flopMetrics.StraightDrawPct),
            new("air", "Air (sans jeu ni tirage)", "Aucune paire faite ni tirage couleur/quinte au flop.", "#64748B", flopMetrics.AirPct)
        };

        var riverItems = new List<PreflopStatItem>
        {
            new("river_straight_flush", "Quinte Flush (River)", "Probabilité de terminer avec une Quinte Flush d'ici la river.", "#DB2777", riverMetrics.StraightFlushPct, riverMetrics.StraightFlushPct / 100.0 * filtered.TotalWeight),
            new("river_quads_plus", "Carré+ (River)", "Probabilité de terminer avec un Carré ou mieux d'ici la river.", "#9333EA", riverMetrics.QuadsPlusPct, riverMetrics.QuadsPlusPct / 100.0 * filtered.TotalWeight),
            new("river_full_plus", "Full / Carré+ (River)", "Probabilité de toucher Full House, Carré ou Quinte Flush d'ici la river.", "#7C3AED", riverMetrics.FullPlusPct, riverMetrics.FullPlusPct / 100.0 * filtered.TotalWeight),
            new("river_flush", "Couleur+ (River)", "Probabilité de compléter une Couleur ou mieux d'ici la river.", "#6366F1", riverMetrics.FlushPlusPct, riverMetrics.FlushPlusPct / 100.0 * filtered.TotalWeight),
            new("river_straight", "Quinte+ (River)", "Probabilité de compléter une Quinte ou mieux d'ici la river.", "#EA580C", riverMetrics.StraightPlusPct, riverMetrics.StraightPlusPct / 100.0 * filtered.TotalWeight),
            new("river_trips_plus", "Brelan+ (River)", "Probabilité d'avoir au moins un Brelan (Set ou Trips) d'ici la river.", "#D97706", riverMetrics.TripsPlusPct, riverMetrics.TripsPlusPct / 100.0 * filtered.TotalWeight),
            new("river_two_pair_plus", "Double Paire+ (River)", "Probabilité de faire Double Paire ou mieux d'ici la river.", "#059669", riverMetrics.TwoPairPlusPct, riverMetrics.TwoPairPlusPct / 100.0 * filtered.TotalWeight),
            new("river_top_pair_plus", "Top Paire+ (River)", "Probabilité de terminer avec Top Paire ou mieux d'ici la river.", "#2563EB", riverMetrics.TopPairPlusPct, riverMetrics.TopPairPlusPct / 100.0 * filtered.TotalWeight),
            new("river_one_pair_plus", "Paire ou mieux (River)", "Probabilité d'avoir au moins une paire à l'abattage (7 cartes).", "#0284C7", riverMetrics.OnePairPlusPct, riverMetrics.OnePairPlusPct / 100.0 * filtered.TotalWeight)
        };

        var flopMadeHands = new List<PostflopCategoryResult>(PostflopAnalyzer.MadeDefinitions.Length);
        for (int i = 0; i < PostflopAnalyzer.MadeDefinitions.Length; i++)
        {
            var def = PostflopAnalyzer.MadeDefinitions[i];
            double pct = flopMetrics.MadePcts[i];
            double wCombos = pct / 100.0 * filtered.TotalWeight;
            flopMadeHands.Add(new PostflopCategoryResult(
                def.Key, def.Label, def.Tooltip, def.Color,
                (int)Math.Round(wCombos), wCombos, pct, []));
        }

        var flopDraws = new List<PostflopCategoryResult>(PostflopAnalyzer.DrawDefinitions.Length);
        for (int i = 0; i < PostflopAnalyzer.DrawDefinitions.Length; i++)
        {
            var def = PostflopAnalyzer.DrawDefinitions[i];
            double pct = flopMetrics.DrawPcts[i];
            double wCombos = pct / 100.0 * filtered.TotalWeight;
            flopDraws.Add(new PostflopCategoryResult(
                def.Key, def.Label, def.Tooltip, def.Color,
                (int)Math.Round(wCombos), wCombos, pct, []));
        }

        return new PreflopStatsResult(
            OriginalCombos: range.Count,
            AvailableCombos: filtered.Count,
            AvailableWeight: filtered.TotalWeight,
            IsExactFlop: useExactFlop,
            GlobalFlopHitPct: flopMetrics.GlobalHitPct,
            AverageShowdownEquityVsRandomPct: riverMetrics.EquityVsRandomPct,
            FlopFrequencies: flopItems,
            RiverProjections: riverItems,
            FlopMadeHands: flopMadeHands,
            FlopDraws: flopDraws,
            RangeDna: new RangeDnaSummary(
                flopMetrics.DnaStrongPct, flopMetrics.DnaStrongPct / 100.0 * filtered.TotalWeight,
                flopMetrics.DnaMediumPct, flopMetrics.DnaMediumPct / 100.0 * filtered.TotalWeight,
                flopMetrics.DnaDrawsPct, flopMetrics.DnaDrawsPct / 100.0 * filtered.TotalWeight,
                flopMetrics.DnaAirPct, flopMetrics.DnaAirPct / 100.0 * filtered.TotalWeight));
    }

    private readonly record struct FlopMetrics(
        double GlobalHitPct,
        double TopPairPlusPct,
        double AnyPairPlusPct,
        double TwoPairPlusPct,
        double FlushDrawPct,
        double StraightDrawPct,
        double AirPct,
        double[] MadePcts,
        double[] DrawPcts,
        double DnaStrongPct,
        double DnaMediumPct,
        double DnaDrawsPct,
        double DnaAirPct);

    private readonly record struct RiverMetrics(
        double OnePairPlusPct,
        double TopPairPlusPct,
        double TwoPairPlusPct,
        double TripsPlusPct,
        double StraightPlusPct,
        double FlushPlusPct,
        double FullPlusPct,
        double QuadsPlusPct,
        double StraightFlushPct,
        double EquityVsRandomPct);

    private static FlopMetrics ComputeExactFlopMetrics(HandRange filtered, ulong deadMask)
    {
        double totalW = 0, globalHitW = 0, topPairPlusW = 0, anyPairPlusW = 0, twoPairPlusW = 0, fdW = 0, sdW = 0, airW = 0;
        var madeW = new double[PostflopAnalyzer.MadeDefinitions.Length];
        var drawW = new double[PostflopAnalyzer.DrawDefinitions.Length];
        var dnaW = new double[4];

        Span<int> deck = stackalloc int[Card.DeckSize];
        foreach (var wc in filtered.CombosSpan)
        {
            var combo = wc.Combo;
            double w = wc.Weight;
            ulong forbidden = deadMask | combo.RawMask;

            int deckLen = 0;
            ulong avail = (~forbidden) & CardMask.AllCardsBits;
            while (avail != 0)
            {
                int idx = BitOperations.TrailingZeroCount(avail);
                deck[deckLen++] = idx;
                avail &= avail - 1;
            }

            for (int i = 0; i < deckLen - 2; i++)
            {
                int c0 = deck[i];
                for (int j = i + 1; j < deckLen - 1; j++)
                {
                    int c1 = deck[j];
                    for (int k = j + 1; k < deckLen; k++)
                    {
                        int c2 = deck[k];
                        EvaluateFlopBoard(
                            combo, c0, c1, c2, w,
                            ref totalW, ref globalHitW, ref topPairPlusW, ref anyPairPlusW,
                            ref twoPairPlusW, ref fdW, ref sdW, ref airW,
                            madeW, drawW, dnaW);
                    }
                }
            }
        }

        double Pct(double v) => totalW > 0 ? PercentageFormatter.ClampPercent((v / totalW) * 100.0) : 0.0;
        var madePcts = new double[madeW.Length];
        for (int i = 0; i < madeW.Length; i++) madePcts[i] = Pct(madeW[i]);
        var drawPcts = new double[drawW.Length];
        for (int i = 0; i < drawW.Length; i++) drawPcts[i] = Pct(drawW[i]);

        return new FlopMetrics(
            Pct(globalHitW), Pct(topPairPlusW), Pct(anyPairPlusW),
            Pct(twoPairPlusW), Pct(fdW), Pct(sdW), Pct(airW),
            madePcts, drawPcts,
            Pct(dnaW[0]), Pct(dnaW[1]), Pct(dnaW[2]), Pct(dnaW[3]));
    }

    private static FlopMetrics ComputeMonteCarloFlopMetrics(HandRange filtered, ulong deadMask, int samples, ulong seed)
    {
        var alias = BuildAlias(filtered.CombosSpan);
        double totalW = 0, globalHitW = 0, topPairPlusW = 0, anyPairPlusW = 0, twoPairPlusW = 0, fdW = 0, sdW = 0, airW = 0;
        var madeW = new double[PostflopAnalyzer.MadeDefinitions.Length];
        var drawW = new double[PostflopAnalyzer.DrawDefinitions.Length];
        var dnaW = new double[4];

        var rng = new Xoshiro(seed);
        Span<int> availDeck = stackalloc int[Card.DeckSize];
        int baseLen = 0;
        ulong availBase = (~deadMask) & CardMask.AllCardsBits;
        while (availBase != 0)
        {
            int idx = BitOperations.TrailingZeroCount(availBase);
            availDeck[baseLen++] = idx;
            availBase &= availBase - 1;
        }

        for (int s = 0; s < samples; s++)
        {
            var combo = filtered.CombosSpan[SampleAlias(alias, ref rng)].Combo;
            ulong forbidden = combo.RawMask;

            int c0 = PickCardExcluding(availDeck, baseLen, ref forbidden, ref rng);
            int c1 = PickCardExcluding(availDeck, baseLen, ref forbidden, ref rng);
            int c2 = PickCardExcluding(availDeck, baseLen, ref forbidden, ref rng);

            EvaluateFlopBoard(
                combo, c0, c1, c2, 1.0,
                ref totalW, ref globalHitW, ref topPairPlusW, ref anyPairPlusW,
                ref twoPairPlusW, ref fdW, ref sdW, ref airW,
                madeW, drawW, dnaW);
        }

        double Pct(double v) => totalW > 0 ? PercentageFormatter.ClampPercent((v / totalW) * 100.0) : 0.0;
        var madePcts = new double[madeW.Length];
        for (int i = 0; i < madeW.Length; i++) madePcts[i] = Pct(madeW[i]);
        var drawPcts = new double[drawW.Length];
        for (int i = 0; i < drawW.Length; i++) drawPcts[i] = Pct(drawW[i]);

        return new FlopMetrics(
            Pct(globalHitW), Pct(topPairPlusW), Pct(anyPairPlusW),
            Pct(twoPairPlusW), Pct(fdW), Pct(sdW), Pct(airW),
            madePcts, drawPcts,
            Pct(dnaW[0]), Pct(dnaW[1]), Pct(dnaW[2]), Pct(dnaW[3]));
    }

    private static void EvaluateFlopBoard(
        Combo combo,
        int b0, int b1, int b2,
        double weight,
        ref double totalW,
        ref double globalHitW,
        ref double topPairPlusW,
        ref double anyPairPlusW,
        ref double twoPairPlusW,
        ref double fdW,
        ref double sdW,
        ref double airW,
        double[] madeW,
        double[] drawW,
        double[] dnaW)
    {
        int r0 = b0 >> 2, r1 = b1 >> 2, r2 = b2 >> 2;
        int d0 = r0, d1 = r1, d2 = r2;
        if (d0 < d1) (d0, d1) = (d1, d0);
        if (d1 < d2) (d1, d2) = (d2, d1);
        if (d0 < d1) (d0, d1) = (d1, d0);

        Rank topBoardRank = (Rank)d0;
        Rank? secondBoardRank = d1 != d0 ? (Rank)d1 : (d2 != d0 ? (Rank)d2 : null);

        Span<int> boardRankCounts = stackalloc int[Card.RankCount];
        Span<int> boardSuitCounts = stackalloc int[Card.SuitCount];
        boardRankCounts[r0]++;
        boardRankCounts[r1]++;
        boardRankCounts[r2]++;
        boardSuitCounts[b0 & 3]++;
        boardSuitCounts[b1 & 3]++;
        boardSuitCounts[b2 & 3]++;
        uint boardRankMask = (1u << r0) | (1u << r1) | (1u << r2);

        ulong mask5 = combo.RawMask | (1UL << b0) | (1UL << b1) | (1UL << b2);
        int score = HandEvaluator.EvaluateMaskUnchecked(mask5);
        var cat = (HandCategory)(score >> HandEvaluation.CategoryShift);

        int madeIdx = PostflopAnalyzer.ClassifyMadeHand(cat, combo, boardRankCounts, topBoardRank, secondBoardRank);
        var drawFlags = PostflopAnalyzer.ClassifyDrawFlags(cat, combo, 3, boardRankMask, boardSuitCounts, topBoardRank);

        bool isTwoPairPlus = cat >= HandCategory.TwoPair;
        bool isAnyPairPlus = cat >= HandCategory.OnePair;
        bool isTopPairPlus = isTwoPairPlus ||
                             (cat == HandCategory.OnePair &&
                              ((combo.IsPair && combo.Card1.Rank > topBoardRank) ||
                               combo.Card1.Rank == topBoardRank ||
                               combo.Card2.Rank == topBoardRank));
        bool hasFlushDraw = cat >= HandCategory.Flush || drawFlags.FlushDraw;
        bool hasStraightDraw = drawFlags.Oesd || drawFlags.Gutshot;
        bool isGlobalHit = isAnyPairPlus || hasFlushDraw || drawFlags.Oesd;
        bool isAir = !isAnyPairPlus && !hasFlushDraw && !hasStraightDraw;

        totalW += weight;
        if (isGlobalHit) globalHitW += weight;
        if (isTopPairPlus) topPairPlusW += weight;
        if (isAnyPairPlus) anyPairPlusW += weight;
        if (isTwoPairPlus) twoPairPlusW += weight;
        if (hasFlushDraw) fdW += weight;
        if (hasStraightDraw) sdW += weight;
        if (isAir) airW += weight;

        madeW[madeIdx] += weight;
        if (drawFlags.FlushDraw) drawW[0] += weight;
        if (drawFlags.Oesd) drawW[1] += weight;
        if (drawFlags.Gutshot) drawW[2] += weight;
        if (drawFlags.ComboDraw) drawW[3] += weight;
        if (drawFlags.BackdoorFd) drawW[4] += weight;
        if (drawFlags.Overcards) drawW[5] += weight;

        if (madeIdx <= 6) dnaW[0] += weight;
        else if (madeIdx <= 11) dnaW[1] += weight;
        else if (drawFlags.HasRealDraw) dnaW[2] += weight;
        else dnaW[3] += weight;
    }

    private static RiverMetrics ComputeRiverProjectionsAndEquity(
        HandRange filtered,
        ulong deadMask,
        int samples,
        ulong seed)
    {
        var alias = BuildAlias(filtered.CombosSpan);

        int[] availDeck = new int[Card.DeckSize];
        int baseLen = 0;
        ulong availBase = (~deadMask) & CardMask.AllCardsBits;
        while (availBase != 0)
        {
            int idx = BitOperations.TrailingZeroCount(availBase);
            availDeck[baseLen++] = idx;
            availBase &= availBase - 1;
        }

        int workerCount = Math.Min(Environment.ProcessorCount, samples);
        long onePairPlus = 0, topPairPlus = 0, twoPairPlus = 0, tripsPlus = 0, straightPlus = 0, flushPlus = 0, fullPlus = 0, quadsPlus = 0, sfCount = 0;
        double equityAcc = 0.0;
        object mergeLock = new();

        Parallel.For(0, workerCount, wIdx =>
        {
            int start = (int)((long)wIdx * samples / workerCount);
            int end = (int)((long)(wIdx + 1) * samples / workerCount);
            int count = end - start;
            if (count <= 0) return;

            var rng = new Xoshiro(SplitMix64(seed + (ulong)wIdx * 0xBF58476D1CE4E5B9UL));
            long lOne = 0, lTop = 0, lTwo = 0, lTrips = 0, lStr = 0, lFl = 0, lFull = 0, lQuads = 0, lSf = 0;
            double lEq = 0.0;
            Span<int> deckSpan = availDeck.AsSpan(0, baseLen);

            for (int s = 0; s < count; s++)
            {
                var hero = filtered.CombosSpan[SampleAlias(alias, ref rng)].Combo;
                ulong forbidden = hero.RawMask;

                // Draw opponent 2 cards from remaining 50 cards (strict card removal)
                int v0 = PickCardExcluding(deckSpan, baseLen, ref forbidden, ref rng);
                int v1 = PickCardExcluding(deckSpan, baseLen, ref forbidden, ref rng);

                // Draw 5-card board from remaining 48 cards
                int b0 = PickCardExcluding(deckSpan, baseLen, ref forbidden, ref rng);
                int b1 = PickCardExcluding(deckSpan, baseLen, ref forbidden, ref rng);
                int b2 = PickCardExcluding(deckSpan, baseLen, ref forbidden, ref rng);
                int b3 = PickCardExcluding(deckSpan, baseLen, ref forbidden, ref rng);
                int b4 = PickCardExcluding(deckSpan, baseLen, ref forbidden, ref rng);

                ulong boardMask = (1UL << b0) | (1UL << b1) | (1UL << b2) | (1UL << b3) | (1UL << b4);
                int heroScore = HandEvaluator.EvaluateMaskUnchecked(hero.RawMask | boardMask);
                int villainScore = HandEvaluator.EvaluateMaskUnchecked((1UL << v0) | (1UL << v1) | boardMask);

                if (heroScore > villainScore) lEq += 1.0;
                else if (heroScore == villainScore) lEq += 0.5;

                var cat = (HandCategory)(heroScore >> HandEvaluation.CategoryShift);
                if (cat >= HandCategory.OnePair) lOne++;
                if (cat >= HandCategory.TwoPair)
                {
                    lTwo++;
                    lTop++;
                }
                else if (cat == HandCategory.OnePair)
                {
                    int topBoardRank = Math.Max(b0 >> 2, Math.Max(b1 >> 2, Math.Max(b2 >> 2, Math.Max(b3 >> 2, b4 >> 2))));
                    if ((hero.IsPair && (int)hero.Card1.Rank > topBoardRank) ||
                        (int)hero.Card1.Rank == topBoardRank ||
                        (int)hero.Card2.Rank == topBoardRank)
                    {
                        lTop++;
                    }
                }

                if (cat >= HandCategory.ThreeOfAKind) lTrips++;
                if (cat >= HandCategory.Straight) lStr++;
                if (cat >= HandCategory.Flush) lFl++;
                if (cat >= HandCategory.FullHouse) lFull++;
                if (cat >= HandCategory.FourOfAKind) lQuads++;
                if (cat >= HandCategory.StraightFlush) lSf++;
            }

            lock (mergeLock)
            {
                onePairPlus += lOne;
                topPairPlus += lTop;
                twoPairPlus += lTwo;
                tripsPlus += lTrips;
                straightPlus += lStr;
                flushPlus += lFl;
                fullPlus += lFull;
                quadsPlus += lQuads;
                sfCount += lSf;
                equityAcc += lEq;
            }
        });

        double Pct(long v) => samples > 0 ? PercentageFormatter.ClampPercent((double)v / samples * 100.0) : 0.0;
        return new RiverMetrics(
            Pct(onePairPlus),
            Pct(topPairPlus),
            Pct(twoPairPlus),
            Pct(tripsPlus),
            Pct(straightPlus),
            Pct(flushPlus),
            Pct(fullPlus),
            Pct(quadsPlus),
            Pct(sfCount),
            samples > 0 ? PercentageFormatter.ClampPercent(equityAcc / samples * 100.0) : 0.0);
    }

    private static int PickCardExcluding(ReadOnlySpan<int> deck, int len, ref ulong forbidden, ref Xoshiro rng)
    {
        while (true)
        {
            int c = deck[rng.NextInt(len)];
            ulong bit = 1UL << c;
            if ((forbidden & bit) == 0)
            {
                forbidden |= bit;
                return c;
            }
        }
    }

    private static (double[] Prob, int[] Alias) BuildAlias(ReadOnlySpan<WeightedCombo> combos)
    {
        int n = combos.Length;
        var prob = new double[n];
        var alias = new int[n];
        var scaled = new double[n];

        double sum = 0.0;
        for (int i = 0; i < n; i++) sum += combos[i].Weight;

        var small = new Stack<int>(n);
        var large = new Stack<int>(n);

        for (int i = 0; i < n; i++)
        {
            scaled[i] = combos[i].Weight * n / sum;
            if (scaled[i] < 1.0) small.Push(i);
            else large.Push(i);
        }

        while (small.Count > 0 && large.Count > 0)
        {
            int l = small.Pop();
            int g = large.Pop();
            prob[l] = scaled[l];
            alias[l] = g;
            scaled[g] = (scaled[g] + scaled[l]) - 1.0;
            if (scaled[g] < 1.0) small.Push(g);
            else large.Push(g);
        }

        while (large.Count > 0)
        {
            int g = large.Pop();
            prob[g] = 1.0;
            alias[g] = g;
        }

        while (small.Count > 0)
        {
            int l = small.Pop();
            prob[l] = 1.0;
            alias[l] = l;
        }

        return (prob, alias);
    }

    private static int SampleAlias((double[] Prob, int[] Alias) table, ref Xoshiro rng)
    {
        int col = rng.NextInt(table.Prob.Length);
        return rng.NextDouble() < table.Prob[col] ? col : table.Alias[col];
    }

    private static long Binomial(int n, int k)
    {
        if (k < 0 || k > n) return 0;
        if (k == 0 || k == n) return 1;
        k = Math.Min(k, n - k);
        long res = 1;
        for (int i = 1; i <= k; i++) res = res * (n - k + i) / i;
        return res;
    }

    private static uint[] BuildStraightWindows()
    {
        var windows = new uint[10];
        windows[0] = WheelMask;
        for (int top = (int)Rank.Six; top <= (int)Rank.Ace; top++)
        {
            windows[top - (int)Rank.Six + 1] = 0b11111u << (top - 4);
        }

        return windows;
    }

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private struct Xoshiro(ulong seed)
    {
        private ulong _s0 = SplitMix64(seed);
        private ulong _s1 = SplitMix64(seed + 1);
        private ulong _s2 = SplitMix64(seed + 2);
        private ulong _s3 = SplitMix64(seed + 3);

        public ulong NextUInt64()
        {
            ulong result = BitOperations.RotateLeft(_s1 * 5, 7) * 9;
            ulong t = _s1 << 17;
            _s2 ^= _s0;
            _s3 ^= _s1;
            _s1 ^= _s2;
            _s0 ^= _s3;
            _s2 ^= t;
            _s3 = BitOperations.RotateLeft(_s3, 45);
            return result;
        }

        public int NextInt(int maxExclusive) =>
            (int)(((ulong)(uint)maxExclusive * (NextUInt64() >> 32)) >> 32);

        public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));
    }
}
