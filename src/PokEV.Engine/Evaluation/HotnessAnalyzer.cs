using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Ranges;

namespace PokEV.Engine.Evaluation;

/// <summary>Mutually exclusive "how does the range hit the board" groups, strongest first.</summary>
public enum HotnessGroup
{
    TwoPairPlus = 0,
    Overpair = 1,
    TopPair = 2,
    MiddlePair = 3,
    WeakPair = 4,
    StrongDraw = 5,
    WeakDraw = 6,
    Backdoor = 7,
    Overcards = 8,
    Air = 9
}

public sealed record HotnessRow(HotnessGroup Group, string Label, int ComboCount, double WeightedCombos, double Percentage);

/// <summary>
/// <paramref name="CellHeat"/> is indexed [row, col] like <see cref="HandMatrix"/>: 0..1 average strength score of the
/// cell's live combos, null when the cell has none.
/// </summary>
public sealed record HotnessResult(
    int AvailableCombos,
    double TotalWeight,
    IReadOnlyList<HotnessRow> Rows,
    double?[,] CellHeat,
    double AverageHeat)
{
    public HotnessRow this[HotnessGroup group] => Rows[(int)group];
}

/// <summary>
/// Flopzilla-style hotness: classifies each live combo by what its hole cards make on the board.
/// Unlike the raw hand category, a pair or two pair that lives only on the board does not count as a made hand.
/// </summary>
public static class HotnessAnalyzer
{
    public static string GetLabel(HotnessGroup group) => group switch
    {
        HotnessGroup.TwoPairPlus => "Deux paires+",
        HotnessGroup.Overpair => "Overpair",
        HotnessGroup.TopPair => "Top paire",
        HotnessGroup.MiddlePair => "Paire moyenne",
        HotnessGroup.WeakPair => "Paire faible",
        HotnessGroup.StrongDraw => "Tirage fort (couleur, bilatéral, combo)",
        HotnessGroup.WeakDraw => "Gutshot",
        HotnessGroup.Backdoor => "Backdoor couleur",
        HotnessGroup.Overcards => "2 overcards",
        _ => "Air"
    };

    /// <summary>Strength score used by the heatmap (1 = hottest).</summary>
    public static double GetScore(HotnessGroup group) => group switch
    {
        HotnessGroup.TwoPairPlus => 1.0,
        HotnessGroup.Overpair => 0.85,
        HotnessGroup.TopPair => 0.70,
        HotnessGroup.MiddlePair => 0.50,
        HotnessGroup.WeakPair => 0.35,
        HotnessGroup.StrongDraw => 0.45,
        HotnessGroup.WeakDraw => 0.25,
        HotnessGroup.Backdoor => 0.12,
        HotnessGroup.Overcards => 0.12,
        _ => 0.0
    };

    public static HotnessResult Analyze(HandRange range, IReadOnlyList<Card> board, IReadOnlyList<Card>? deadCards = null)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(board);
        if (board.Count is < 3 or > 5)
        {
            throw new ArgumentException($"Hotness needs 3, 4 or 5 board cards (got {board.Count}).", nameof(board));
        }

        var boardMask = CardMask.FromCards(board);
        var deadMask = deadCards is { Count: > 0 } ? CardMask.FromCards(deadCards) : CardMask.Empty;
        var live = range.ApplyCardRemoval(boardMask | deadMask);

        uint boardRankMask = 0;
        Span<int> boardRankCounts = stackalloc int[Card.RankCount];
        Span<int> boardSuitCounts = stackalloc int[Card.SuitCount];
        foreach (var c in board)
        {
            boardRankMask |= c.RankBit;
            boardRankCounts[(int)c.Rank]++;
            boardSuitCounts[(int)c.Suit]++;
        }

        var distinctRanks = board.Select(c => c.Rank).Distinct().OrderByDescending(r => r).ToArray();
        Rank top = distinctRanks[0];
        Rank? second = distinctRanks.Length > 1 ? distinctRanks[1] : null;

        var weights = new double[10];
        var counts = new int[10];
        var heatSum = new double[13, 13];
        var heatWeight = new double[13, 13];
        Span<Card> cards = stackalloc Card[2 + board.Count];
        for (int i = 0; i < board.Count; i++) cards[i] = board[i];

        foreach (var wc in live.CombosSpan)
        {
            var combo = wc.Combo;
            cards[board.Count] = combo.Card1;
            cards[board.Count + 1] = combo.Card2;
            var category = HandEvaluator.Evaluate(cards).Category;

            var group = Classify(category, combo, board.Count, boardRankMask, boardRankCounts, boardSuitCounts, top, second);
            weights[(int)group] += wc.Weight;
            counts[(int)group]++;

            var (row, col) = HandMatrix.GetCellCoordinates(combo);
            heatSum[row, col] += wc.Weight * GetScore(group);
            heatWeight[row, col] += wc.Weight;
        }

        double total = live.TotalWeight;
        var rows = new HotnessRow[10];
        for (int g = 0; g < 10; g++)
        {
            double pct = total > 0.0 ? PercentageFormatter.ClampPercent(weights[g] / total * 100.0) : 0.0;
            rows[g] = new HotnessRow((HotnessGroup)g, GetLabel((HotnessGroup)g), counts[g], weights[g], pct);
        }

        var cellHeat = new double?[13, 13];
        double heatTotal = 0.0;
        for (int r = 0; r < 13; r++)
        {
            for (int c = 0; c < 13; c++)
            {
                if (heatWeight[r, c] > 0.0)
                {
                    cellHeat[r, c] = heatSum[r, c] / heatWeight[r, c];
                    heatTotal += heatSum[r, c];
                }
            }
        }

        return new HotnessResult(live.Count, total, rows, cellHeat, total > 0.0 ? heatTotal / total : 0.0);
    }

    internal static HotnessGroup Classify(
        HandCategory category,
        Combo combo,
        int boardCount,
        uint boardRankMask,
        ReadOnlySpan<int> boardRankCounts,
        ReadOnlySpan<int> boardSuitCounts,
        Rank top,
        Rank? second)
    {
        Rank r1 = combo.Card1.Rank, r2 = combo.Card2.Rank;
        bool pocketPair = combo.IsPair;
        bool hits1 = boardRankCounts[(int)r1] > 0;
        bool hits2 = boardRankCounts[(int)r2] > 0;

        if (category >= HandCategory.Straight)
        {
            return HotnessGroup.TwoPairPlus;
        }

        if (category == HandCategory.ThreeOfAKind && (pocketPair || hits1 || hits2))
        {
            return HotnessGroup.TwoPairPlus; // set or trips made with a hole card
        }

        if (category == HandCategory.TwoPair && !pocketPair && hits1 && hits2)
        {
            return HotnessGroup.TwoPairPlus; // both hole cards pair the board
        }

        // One pair made with the hole cards (board pairs alone do not count).
        if (pocketPair && category >= HandCategory.OnePair && !hits1)
        {
            if (r1 > top) return HotnessGroup.Overpair;
            return second is not null && r1 > second.Value ? HotnessGroup.MiddlePair : HotnessGroup.WeakPair;
        }

        if (!pocketPair && (hits1 || hits2))
        {
            Rank paired = hits1 && hits2 ? (r1 > r2 ? r1 : r2) : (hits1 ? r1 : r2);
            if (paired == top) return HotnessGroup.TopPair;
            return second is not null && paired == second.Value ? HotnessGroup.MiddlePair : HotnessGroup.WeakPair;
        }

        if (boardCount < 5)
        {
            var flags = PostflopAnalyzer.ClassifyDrawFlags(category, combo, boardCount, boardRankMask, boardSuitCounts, top);
            if (flags.FlushDraw || flags.Oesd) return HotnessGroup.StrongDraw;
            if (flags.Gutshot) return HotnessGroup.WeakDraw;
            if (flags.BackdoorFd) return HotnessGroup.Backdoor;
        }

        return r1 > top && r2 > top ? HotnessGroup.Overcards : HotnessGroup.Air;
    }
}
