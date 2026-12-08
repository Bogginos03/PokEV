using System.Numerics;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;

namespace PokEV.Engine.Evaluation;

/// <summary>
/// Single bucket in a Flopzilla-style postflop hand/draw breakdown.
/// </summary>
public sealed record PostflopCategoryResult(
    string Key,
    string Label,
    string Tooltip,
    string AccentColorHex,
    int ComboCount,
    double WeightedCombos,
    double Percentage,
    IReadOnlyList<Combo> MatchingCombos);

/// <summary>
/// 4-part high-level "Range DNA" partition (sums to 100% of available weighted combos).
/// </summary>
public sealed record RangeDnaSummary(
    double StrongHandsPct,
    double StrongHandsWeight,
    double MediumHandsPct,
    double MediumHandsWeight,
    double PureDrawsPct,
    double PureDrawsWeight,
    double AirPct,
    double AirWeight);

/// <summary>
/// Full postflop decomposition of a HandRange on a given 3-, 4-, or 5-card board.
/// </summary>
public sealed record PostflopAnalysisResult(
    int OriginalCombos,
    double OriginalWeight,
    int AvailableCombos,
    double AvailableWeight,
    RangeDnaSummary RangeDna,
    IReadOnlyList<PostflopCategoryResult> MadeHands,
    IReadOnlyList<PostflopCategoryResult> Draws)
{
    public int BlockedCombos => OriginalCombos - AvailableCombos;
    public double BlockedWeight => OriginalWeight - AvailableWeight;
    public double BlockedPercentage => OriginalWeight > 0 ? PercentageFormatter.ClampPercent((BlockedWeight / OriginalWeight) * 100.0) : 0.0;
}

/// <summary>
/// Flopzilla-style postflop hand strength, draw, Range DNA, and card-removal analyzer.
/// </summary>
public static class PostflopAnalyzer
{
    private const uint WheelMask = 0b1_0000_0000_1111u;

    private static readonly uint[] StraightWindows = BuildStraightWindows();

    internal static readonly (string Key, string Label, string Tooltip, string Color)[] MadeDefinitions =
    [
        ("straight_flush", "Quinte Flush", "Suite de 5 cartes de la même couleur.", "#DB2777"),
        ("quads", "Carré", "Quatre cartes de même rang.", "#9333EA"),
        ("full_house", "Full House", "Un brelan accompagné d'une paire.", "#7C3AED"),
        ("flush", "Couleur (Flush)", "Cinq cartes de la même enseigne.", "#6366F1"),
        ("straight", "Quinte (Straight)", "Cinq cartes qui se suivent.", "#EA580C"),
        ("set", "Brelan (Set)", "Paire en main touchant une carte du board (très dissimulé).", "#D97706"),
        ("trips", "Brelan (Trips)", "Une carte en main combinée avec une paire sur le board.", "#CA8A04"),
        ("two_pair", "Double Paire", "Deux paires distinctes.", "#059669"),
        ("overpair", "Overpair", "Paire en main supérieure à la plus haute carte du board.", "#0284C7"),
        ("top_pair", "Top Paire", "Paire formée avec la carte la plus haute du board.", "#2563EB"),
        ("mid_pair", "Paire Intermédiaire", "Paire avec la deuxième carte du board ou entre la 1re et la 2e.", "#3B82F6"),
        ("low_pair", "Paire Basse / Underpair", "Paire inférieure ou paire sur le board uniquement.", "#64748B"),
        ("high_card", "Hauteur / Air", "Aucune paire faite au showdown pour l'instant.", "#94A3B8")
    ];

    internal static readonly (string Key, string Label, string Tooltip, string Color)[] DrawDefinitions =
    [
        ("flush_draw", "Tirage Couleur (FD)", "Flush Draw : 4 cartes de la même couleur (9 outs pour toucher couleur).", "#0D9488"),
        ("oesd", "Tirage Quinte Bilatéral (OESD)", "Open-Ended Straight Draw : tirage suite ouvert par les deux bouts (8 outs).", "#D97706"),
        ("gutshot", "Tirage Quinte Ventrale (GS)", "Gutshot : tirage suite intérieur nécessitant 1 rang précis (4 outs).", "#EAB308"),
        ("combo_draw", "Combo Draw (FD + Quinte)", "Main combinant tirage couleur et tirage quinte (12 à 15+ outs).", "#DB2777"),
        ("backdoor_fd", "Backdoor Couleur (BDFD)", "3 cartes d'une couleur au flop : nécessite turn et river assortis.", "#14B8A6"),
        ("overcards", "2 Overcards (sans paire)", "Deux cartes en main supérieures à la plus haute carte du board (6 outs).", "#64748B")
    ];

    internal readonly record struct DrawFlags(
        bool FlushDraw,
        bool Oesd,
        bool Gutshot,
        bool ComboDraw,
        bool BackdoorFd,
        bool Overcards)
    {
        public bool HasRealDraw => FlushDraw || Oesd || Gutshot;
    }

    public static PostflopAnalysisResult Analyze(
        HandRange range,
        IReadOnlyList<Card> board,
        IReadOnlyList<Card>? deadCards = null)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(board);

        if (board.Count is < 3 or > 5)
        {
            throw new ArgumentException($"Postflop analysis requires 3, 4, or 5 board cards (got {board.Count}).", nameof(board));
        }

        var boardMask = CardMask.FromCards(board);
        var deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards) : CardMask.Empty;
        if (boardMask.Overlaps(deadMask))
        {
            throw new ArgumentException("Board cards and dead cards cannot overlap.");
        }

        var filtered = range.ApplyCardRemoval(boardMask | deadMask);
        double totalWeight = filtered.TotalWeight;

        uint boardRankMask = 0;
        Span<int> boardRankCounts = stackalloc int[Card.RankCount];
        Span<int> boardSuitCounts = stackalloc int[Card.SuitCount];
        var boardRanksDesc = new List<Rank>(board.Count);

        for (int i = 0; i < board.Count; i++)
        {
            var c = board[i];
            boardRankMask |= c.RankBit;
            boardRankCounts[(int)c.Rank]++;
            boardSuitCounts[(int)c.Suit]++;
            boardRanksDesc.Add(c.Rank);
        }

        var distinctBoardRanksDesc = boardRanksDesc.Distinct().OrderByDescending(r => r).ToArray();
        Rank topBoardRank = distinctBoardRanksDesc[0];
        Rank? secondBoardRank = distinctBoardRanksDesc.Length >= 2 ? distinctBoardRanksDesc[1] : null;

        var madeDefs = MadeDefinitions;

        var madeCounters = new BucketAccumulator[madeDefs.Length];
        for (int i = 0; i < madeDefs.Length; i++)
        {
            madeCounters[i] = new BucketAccumulator(madeDefs[i].Key, madeDefs[i].Label, madeDefs[i].Tooltip, madeDefs[i].Color);
        }

        bool canDraw = board.Count < 5;
        var drawDefs = DrawDefinitions;

        var drawCounters = new BucketAccumulator[drawDefs.Length];
        for (int i = 0; i < drawDefs.Length; i++)
        {
            drawCounters[i] = new BucketAccumulator(drawDefs[i].Key, drawDefs[i].Label, drawDefs[i].Tooltip, drawDefs[i].Color);
        }

        double strongWeight = 0.0;
        double mediumWeight = 0.0;
        double pureDrawsWeight = 0.0;
        double airWeight = 0.0;

        Span<Card> combinedCards = stackalloc Card[2 + board.Count];
        for (int i = 0; i < board.Count; i++)
        {
            combinedCards[i] = board[i];
        }

        foreach (var wc in filtered.CombosSpan)
        {
            var combo = wc.Combo;
            combinedCards[board.Count] = combo.Card1;
            combinedCards[board.Count + 1] = combo.Card2;

            var eval = HandEvaluator.Evaluate(combinedCards);
            int madeIdx = ClassifyMadeHand(
                eval.Category,
                combo,
                boardRankCounts,
                topBoardRank,
                secondBoardRank);

            madeCounters[madeIdx].Add(combo, wc.Weight);

            bool hasRealDraw = false;
            if (canDraw)
            {
                hasRealDraw = ClassifyDraws(
                    eval.Category,
                    wc,
                    board.Count,
                    boardRankMask,
                    boardSuitCounts,
                    topBoardRank,
                    drawCounters);
            }

            // Range DNA 4-way partition
            if (madeIdx <= 6) // Straight Flush .. Set / Trips
            {
                strongWeight += wc.Weight;
            }
            else if (madeIdx <= 11) // Two Pair .. Low Pair
            {
                mediumWeight += wc.Weight;
            }
            else if (hasRealDraw) // High Card with Flush Draw, OESD, or Gutshot
            {
                pureDrawsWeight += wc.Weight;
            }
            else
            {
                airWeight += wc.Weight;
            }
        }

        var madeResults = madeCounters
            .Select(c => c.ToResult(totalWeight))
            .ToList();

        var drawResults = canDraw
            ? drawCounters
                .Where(c => board.Count == 3 || c.Key != "backdoor_fd")
                .Select(c => c.ToResult(totalWeight))
                .ToList()
            : [];

        double Pct(double w) => totalWeight > 0 ? PercentageFormatter.ClampPercent((w / totalWeight) * 100.0) : 0.0;
        var dna = new RangeDnaSummary(
            Pct(strongWeight), strongWeight,
            Pct(mediumWeight), mediumWeight,
            Pct(pureDrawsWeight), pureDrawsWeight,
            Pct(airWeight), airWeight);

        return new PostflopAnalysisResult(
            range.Count,
            range.TotalWeight,
            filtered.Count,
            totalWeight,
            dna,
            madeResults,
            drawResults);
    }

    internal static int ClassifyMadeHand(
        HandCategory category,
        Combo combo,
        ReadOnlySpan<int> boardRankCounts,
        Rank topBoardRank,
        Rank? secondBoardRank)
    {
        switch (category)
        {
            case HandCategory.StraightFlush: return 0;
            case HandCategory.FourOfAKind: return 1;
            case HandCategory.FullHouse: return 2;
            case HandCategory.Flush: return 3;
            case HandCategory.Straight: return 4;
            case HandCategory.ThreeOfAKind:
                return combo.IsPair && boardRankCounts[(int)combo.Card1.Rank] == 1 ? 5 : 6;
            case HandCategory.TwoPair: return 7;
            case HandCategory.OnePair:
            {
                Rank r1 = combo.Card1.Rank;
                Rank r2 = combo.Card2.Rank;
                if (combo.IsPair)
                {
                    if (r1 > topBoardRank) return 8;
                    if (secondBoardRank is not null && r1 > secondBoardRank.Value) return 10;
                    return 11;
                }

                if (r1 == topBoardRank || r2 == topBoardRank)
                {
                    return 9;
                }

                if (secondBoardRank is not null && (r1 == secondBoardRank.Value || r2 == secondBoardRank.Value))
                {
                    return 10;
                }

                return 11;
            }
            default:
                return 12;
        }
    }

    internal static DrawFlags ClassifyDrawFlags(
        HandCategory madeCategory,
        Combo combo,
        int boardCount,
        uint boardRankMask,
        ReadOnlySpan<int> boardSuitCounts,
        Rank topBoardRank)
    {
        bool hasFlushDraw = false;
        bool hasBackdoorFd = false;

        if (madeCategory < HandCategory.Flush)
        {
            for (int s = 0; s < Card.SuitCount; s++)
            {
                int holeSuitCount = (combo.Card1.Suit == (Suit)s ? 1 : 0) + (combo.Card2.Suit == (Suit)s ? 1 : 0);
                if (holeSuitCount == 0)
                {
                    continue;
                }

                int totalSuit = boardSuitCounts[s] + holeSuitCount;
                if (totalSuit == 4 && boardSuitCounts[s] < 4)
                {
                    hasFlushDraw = true;
                }
                else if (boardCount == 3 && totalSuit == 3)
                {
                    hasBackdoorFd = true;
                }
            }
        }

        bool hasOesd = false;
        bool hasGutshot = false;

        if (madeCategory < HandCategory.Straight)
        {
            uint holeRankMask = combo.Card1.RankBit | combo.Card2.RankBit;
            uint combinedMask = boardRankMask | holeRankMask;
            uint straightOutRanks = 0;

            for (int w = 0; w < StraightWindows.Length; w++)
            {
                uint window = StraightWindows[w];
                if ((holeRankMask & window) == 0)
                {
                    continue;
                }

                uint present = combinedMask & window;
                if (BitOperations.PopCount(present) == 4)
                {
                    straightOutRanks |= window ^ present;
                }
            }

            int outRankCount = BitOperations.PopCount(straightOutRanks);
            if (outRankCount >= 2)
            {
                hasOesd = true;
            }
            else if (outRankCount == 1)
            {
                hasGutshot = true;
            }
        }

        bool hasOvercards = madeCategory == HandCategory.HighCard &&
                            combo.Card1.Rank > topBoardRank &&
                            combo.Card2.Rank > topBoardRank;

        return new DrawFlags(
            FlushDraw: hasFlushDraw,
            Oesd: hasOesd,
            Gutshot: hasGutshot,
            ComboDraw: hasFlushDraw && (hasOesd || hasGutshot),
            BackdoorFd: !hasFlushDraw && hasBackdoorFd,
            Overcards: hasOvercards);
    }

    private static bool ClassifyDraws(
        HandCategory madeCategory,
        WeightedCombo wc,
        int boardCount,
        uint boardRankMask,
        ReadOnlySpan<int> boardSuitCounts,
        Rank topBoardRank,
        BucketAccumulator[] drawCounters)
    {
        var combo = wc.Combo;
        double weight = wc.Weight;
        var flags = ClassifyDrawFlags(madeCategory, combo, boardCount, boardRankMask, boardSuitCounts, topBoardRank);

        if (flags.FlushDraw) drawCounters[0].Add(combo, weight);
        if (flags.Oesd) drawCounters[1].Add(combo, weight);
        if (flags.Gutshot) drawCounters[2].Add(combo, weight);
        if (flags.ComboDraw) drawCounters[3].Add(combo, weight);
        if (flags.BackdoorFd) drawCounters[4].Add(combo, weight);
        if (flags.Overcards) drawCounters[5].Add(combo, weight);

        return flags.HasRealDraw;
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

    private sealed class BucketAccumulator(string key, string label, string tooltip, string colorHex)
    {
        private readonly List<Combo> _combos = [];
        private double _weightedSum;

        public string Key { get; } = key;

        public void Add(Combo combo, double weight)
        {
            _combos.Add(combo);
            _weightedSum += weight;
        }

        public PostflopCategoryResult ToResult(double totalWeight) =>
            new(
                Key,
                label,
                tooltip,
                colorHex,
                _combos.Count,
                _weightedSum,
                totalWeight > 0 ? PercentageFormatter.ClampPercent((_weightedSum / totalWeight) * 100.0) : 0.0,
                _combos);
    }
}
