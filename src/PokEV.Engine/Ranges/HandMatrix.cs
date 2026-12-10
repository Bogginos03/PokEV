using System.Globalization;
using System.Text;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;

namespace PokEV.Engine.Ranges;

/// <summary>
/// Represents a single cell in the standard 13x13 starting-hand matrix.
/// </summary>
public readonly record struct MatrixCell(
    int Row,
    int Col,
    string Label,
    int MaxCombos,
    int ActiveCombos,
    double TotalWeight,
    double AverageWeight,
    bool IsUniform)
{
    public bool IsPair => Row == Col;
    public bool IsSuited => Row < Col;
    public bool IsOffsuit => Row > Col;
    public bool IsSelected => ActiveCombos > 0;
    public double HandFrequency => ActiveCombos > 0 ? Math.Clamp(TotalWeight / ActiveCombos, 0.0, 1.0) : 0.0;
}

/// <summary>
/// Projects a HandRange onto the 13x13 starting-hand grid (Ace top-left to Deuce bottom-right)
/// and provides lossless formatting back to standard range syntax.
/// </summary>
public sealed class HandMatrix
{
    public const int Size = 13;
    public const int CellCount = Size * Size;

    private static readonly Rank[] RanksDescending =
    [
        Rank.Ace, Rank.King, Rank.Queen, Rank.Jack, Rank.Ten, Rank.Nine, Rank.Eight,
        Rank.Seven, Rank.Six, Rank.Five, Rank.Four, Rank.Three, Rank.Two
    ];

    private readonly MatrixCell[] _cells;

    private HandMatrix(MatrixCell[] cells)
    {
        _cells = cells;
    }

    public IReadOnlyList<MatrixCell> Cells => _cells;

    public MatrixCell this[int row, int col]
    {
        get
        {
            if ((uint)row >= Size || (uint)col >= Size)
            {
                throw new ArgumentOutOfRangeException(nameof(row), "Matrix coordinates must be in [0, 12].");
            }

            return _cells[row * Size + col];
        }
    }

    public static string GetCellLabel(int row, int col)
    {
        Rank r1 = RanksDescending[row];
        Rank r2 = RanksDescending[col];
        char c1 = Card.RankToChar(r1);
        char c2 = Card.RankToChar(r2);

        if (row == col)
        {
            return $"{c1}{c2}";
        }

        if (row < col)
        {
            return $"{c1}{c2}s";
        }

        return $"{c2}{c1}o";
    }

    public static int GetCellMaxCombos(int row, int col) =>
        row == col ? 6 : (row < col ? 4 : 12);

    public static (int Row, int Col) GetCellCoordinates(Combo combo)
    {
        int highIdx = Size - 1 - (int)combo.Card1.Rank;
        int lowIdx = Size - 1 - (int)combo.Card2.Rank;

        if (combo.IsPair)
        {
            return (highIdx, highIdx);
        }

        // Note: Card1.Rank > Card2.Rank, so highIdx < lowIdx in descending rank order
        return combo.IsSuited ? (highIdx, lowIdx) : (lowIdx, highIdx);
    }

    public static HandMatrix FromRange(HandRange range)
    {
        ArgumentNullException.ThrowIfNull(range);

        Span<int> activeCounts = stackalloc int[CellCount];
        Span<double> weightSums = stackalloc double[CellCount];
        Span<double> firstWeights = stackalloc double[CellCount];
        Span<bool> uniformFlags = stackalloc bool[CellCount];
        uniformFlags.Fill(true);

        var combos = range.CombosSpan;
        for (int i = 0; i < combos.Length; i++)
        {
            var wc = combos[i];
            var (row, col) = GetCellCoordinates(wc.Combo);
            int cellIdx = row * Size + col;

            if (activeCounts[cellIdx] == 0)
            {
                firstWeights[cellIdx] = wc.Weight;
            }
            else if (Math.Abs(firstWeights[cellIdx] - wc.Weight) > 1e-6)
            {
                uniformFlags[cellIdx] = false;
            }

            activeCounts[cellIdx]++;
            weightSums[cellIdx] += wc.Weight;
        }

        var cells = new MatrixCell[CellCount];
        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                int idx = r * Size + c;
                int maxCombos = GetCellMaxCombos(r, c);
                int active = activeCounts[idx];
                double sum = weightSums[idx];
                bool isUniform = active == 0 || (active == maxCombos && uniformFlags[idx]);

                cells[idx] = new MatrixCell(
                    Row: r,
                    Col: c,
                    Label: GetCellLabel(r, c),
                    MaxCombos: maxCombos,
                    ActiveCombos: active,
                    TotalWeight: sum,
                    AverageWeight: sum / maxCombos,
                    IsUniform: isUniform);
            }
        }

        return new HandMatrix(cells);
    }

    /// <summary>
    /// Updates the weight of a single 13x13 cell in <paramref name="range"/> and returns the updated HandRange.
    /// </summary>
    public static HandRange SetCellWeight(HandRange range, int row, int col, double weight)
    {
        ArgumentNullException.ThrowIfNull(range);
        if ((uint)row >= Size || (uint)col >= Size)
        {
            throw new ArgumentOutOfRangeException(nameof(row));
        }

        if (double.IsNaN(weight) || weight < 0.0 || weight > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(weight));
        }

        string label = GetCellLabel(row, col);
        var cellRange = RangeParser.Parse(label);

        var dict = new Dictionary<short, WeightedCombo>(range.Count + 12);
        foreach (var wc in range.Combos)
        {
            dict[wc.Combo.Id] = wc;
        }

        foreach (var wc in cellRange.Combos)
        {
            if (weight <= 0.0)
            {
                dict.Remove(wc.Combo.Id);
            }
            else
            {
                dict[wc.Combo.Id] = new WeightedCombo(wc.Combo, weight);
            }
        }

        return HandRange.FromCombos(dict.Values);
    }

    /// <summary>
    /// Equilab-style '+' shortcut from a 13x13 cell:
    /// - Pair (row == col): selects all pairs from (row, row) up to AA (0, 0), e.g. 66+.
    /// - Suited (row &lt; col): selects all suited hands on the same row up to (row, row+1), e.g. A5s+.
    /// - Offsuit (row &gt; col): selects all offsuit hands on the same column up to (col+1, col), e.g. K7o+.
    /// </summary>
    public static HandRange SelectPlusRange(HandRange range, int row, int col, double weight)
    {
        ArgumentNullException.ThrowIfNull(range);
        if ((uint)row >= Size || (uint)col >= Size)
        {
            throw new ArgumentOutOfRangeException(nameof(row));
        }

        if (double.IsNaN(weight) || weight < 0.0 || weight > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(weight));
        }

        var dict = new Dictionary<short, WeightedCombo>(range.Count + 64);
        foreach (var wc in range.Combos)
        {
            dict[wc.Combo.Id] = wc;
        }

        void ApplyCell(int r, int c)
        {
            var cellRange = RangeParser.Parse(GetCellLabel(r, c));
            foreach (var wc in cellRange.Combos)
            {
                if (weight <= 0.0)
                {
                    dict.Remove(wc.Combo.Id);
                }
                else
                {
                    dict[wc.Combo.Id] = new WeightedCombo(wc.Combo, weight);
                }
            }
        }

        if (row == col)
        {
            // Pairs: row down to 0 (AA)
            for (int r = row; r >= 0; r--)
            {
                ApplyCell(r, r);
            }
        }
        else if (row < col)
        {
            // Suited: same row, col down to row + 1
            for (int c = col; c >= row + 1; c--)
            {
                ApplyCell(row, c);
            }
        }
        else
        {
            // Offsuit: same column, row down to col + 1
            for (int r = row; r >= col + 1; r--)
            {
                ApplyCell(r, col);
            }
        }

        return HandRange.FromCombos(dict.Values);
    }

    /// <summary>
    /// Updates the weight of multiple 13x13 cells in <paramref name="range"/> in a single pass.
    /// </summary>
    public static HandRange SetCellsWeight(
        HandRange range,
        IEnumerable<(int Row, int Col)> cells,
        double weight)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(cells);
        if (double.IsNaN(weight) || weight < 0.0 || weight > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(weight));
        }

        var dict = new Dictionary<short, WeightedCombo>(range.Count + 64);
        foreach (var wc in range.Combos)
        {
            dict[wc.Combo.Id] = wc;
        }

        foreach (var (row, col) in cells)
        {
            if ((uint)row >= Size || (uint)col >= Size)
            {
                continue;
            }

            var cellRange = RangeParser.Parse(GetCellLabel(row, col));
            foreach (var wc in cellRange.Combos)
            {
                if (weight <= 0.0)
                {
                    dict.Remove(wc.Combo.Id);
                }
                else
                {
                    dict[wc.Combo.Id] = new WeightedCombo(wc.Combo, weight);
                }
            }
        }

        return HandRange.FromCombos(dict.Values);
    }

    /// <summary>
    /// Computes the matrix interval covered between an anchor cell and a target cell:
    /// horizontal on same row, vertical on same column, parallel diagonal when |dr| == |dc|,
    /// or bounding rectangle otherwise.
    /// </summary>
    public static IReadOnlyList<(int Row, int Col)> GetIntervalCells(
        int startRow,
        int startCol,
        int endRow,
        int endCol)
    {
        if ((uint)startRow >= Size || (uint)startCol >= Size ||
            (uint)endRow >= Size || (uint)endCol >= Size)
        {
            return [];
        }

        var result = new List<(int Row, int Col)>();
        int dr = endRow - startRow;
        int dc = endCol - startCol;

        if (startRow == endRow)
        {
            int step = dc >= 0 ? 1 : -1;
            for (int c = startCol; c != endCol + step; c += step)
            {
                result.Add((startRow, c));
            }
        }
        else if (startCol == endCol)
        {
            int step = dr >= 0 ? 1 : -1;
            for (int r = startRow; r != endRow + step; r += step)
            {
                result.Add((r, startCol));
            }
        }
        else if (Math.Abs(dr) == Math.Abs(dc))
        {
            int stepR = dr >= 0 ? 1 : -1;
            int stepC = dc >= 0 ? 1 : -1;
            int steps = Math.Abs(dr);
            for (int i = 0; i <= steps; i++)
            {
                result.Add((startRow + i * stepR, startCol + i * stepC));
            }
        }
        else
        {
            int minR = Math.Min(startRow, endRow);
            int maxR = Math.Max(startRow, endRow);
            int minC = Math.Min(startCol, endCol);
            int maxC = Math.Max(startCol, endCol);
            for (int r = minR; r <= maxR; r++)
            {
                for (int c = minC; c <= maxC; c++)
                {
                    result.Add((r, c));
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Adds all Broadway hands (both cards Ten or higher) or all Suited hands at 100% weight.
    /// </summary>
    public static HandRange AddBroadway(HandRange range)
    {
        var cells = new List<(int Row, int Col)>(25);
        // RanksDescending: 0=A, 1=K, 2=Q, 3=J, 4=T
        for (int r = 0; r <= 4; r++)
        {
            for (int c = 0; c <= 4; c++)
            {
                cells.Add((r, c));
            }
        }

        return SetCellsWeight(range, cells, 1.0);
    }

    public static HandRange AddSuited(HandRange range)
    {
        var cells = new List<(int Row, int Col)>(78);
        for (int r = 0; r < Size - 1; r++)
        {
            for (int c = r + 1; c < Size; c++)
            {
                cells.Add((r, c));
            }
        }

        return SetCellsWeight(range, cells, 1.0);
    }

    public static HandRange AddPocketPairs(HandRange range)
    {
        var cells = new List<(int Row, int Col)>(Size);
        for (int r = 0; r < Size; r++)
        {
            cells.Add((r, r));
        }

        return SetCellsWeight(range, cells, 1.0);
    }

    /// <summary>
    /// Formats a HandRange into compact standard poker range notation (e.g. "TT+, AJs+, 50%:A5s").
    /// Re-parsing the output produces the equivalent HandRange.
    /// </summary>
    public static string FormatCompact(HandRange range)
    {
        ArgumentNullException.ThrowIfNull(range);
        if (range.IsEmpty)
        {
            return string.Empty;
        }

        if (range.Count == Combo.TotalCombos)
        {
            bool allOne = true;
            foreach (var wc in range.CombosSpan)
            {
                if (Math.Abs(wc.Weight - 1.0) > 1e-6)
                {
                    allOne = false;
                    break;
                }
            }

            if (allOne)
            {
                return "random";
            }
        }

        var matrix = FromRange(range);
        var tokens = new List<string>();
        var nonUniformCells = new HashSet<(int Row, int Col)>();

        // Group uniform cells by rounded weight (descending weight, 1.0 first)
        var weightGroups = new SortedDictionary<double, List<MatrixCell>>(Comparer<double>.Create((a, b) => b.CompareTo(a)));
        for (int r = 0; r < Size; r++)
        {
            for (int c = 0; c < Size; c++)
            {
                var cell = matrix[r, c];
                if (!cell.IsSelected)
                {
                    continue;
                }

                if (!cell.IsUniform)
                {
                    nonUniformCells.Add((r, c));
                    continue;
                }

                double w = Math.Round(cell.AverageWeight, 4);
                if (!weightGroups.TryGetValue(w, out var list))
                {
                    list = [];
                    weightGroups[w] = list;
                }

                list.Add(cell);
            }
        }

        foreach (var (weight, cells) in weightGroups)
        {
            string prefix = Math.Abs(weight - 1.0) <= 1e-4
                ? string.Empty
                : $"{FormatPercent(weight)}:";

            // 1. Pairs (diagonal r == c, r=0 is AA .. r=12 is 22)
            var pairFlags = new bool[Size];
            foreach (var cell in cells)
            {
                if (cell.IsPair) pairFlags[cell.Row] = true;
            }
            AppendPairRuns(pairFlags, prefix, tokens);

            // 2. Suited (r < c, fixed high r, varying low c from r+1..12)
            for (int r = 0; r < Size - 1; r++)
            {
                var colFlags = new bool[Size];
                foreach (var cell in cells)
                {
                    if (cell.IsSuited && cell.Row == r) colFlags[cell.Col] = true;
                }
                AppendHighLowRuns(r, colFlags, isSuited: true, prefix, tokens);
            }

            // 3. Offsuit (r > c, fixed high c, varying low r from c+1..12)
            for (int c = 0; c < Size - 1; c++)
            {
                var rowFlags = new bool[Size];
                foreach (var cell in cells)
                {
                    if (cell.IsOffsuit && cell.Col == c) rowFlags[cell.Row] = true;
                }
                AppendHighLowRuns(c, rowFlags, isSuited: false, prefix, tokens);
            }
        }

        // Emit explicit combos for partially filled / mixed-weight cells
        if (nonUniformCells.Count > 0)
        {
            foreach (var wc in range.CombosSpan)
            {
                if (nonUniformCells.Contains(GetCellCoordinates(wc.Combo)))
                {
                    tokens.Add(wc.ToString());
                }
            }
        }

        return string.Join(", ", tokens);
    }

    private static void AppendPairRuns(bool[] pairFlags, string prefix, List<string> tokens)
    {
        int i = 0;
        while (i < Size)
        {
            if (!pairFlags[i])
            {
                i++;
                continue;
            }

            int start = i;
            while (i + 1 < Size && pairFlags[i + 1])
            {
                i++;
            }

            int end = i;
            if (start == 0 && end > start)
            {
                tokens.Add($"{prefix}{GetCellLabel(end, end)}+");
            }
            else if (end > start)
            {
                tokens.Add($"{prefix}{GetCellLabel(end, end)}-{GetCellLabel(start, start)}");
            }
            else
            {
                tokens.Add($"{prefix}{GetCellLabel(start, start)}");
            }

            i++;
        }
    }

    private static void AppendHighLowRuns(int highIdx, bool[] lowFlags, bool isSuited, string prefix, List<string> tokens)
    {
        int i = highIdx + 1;
        while (i < Size)
        {
            if (!lowFlags[i])
            {
                i++;
                continue;
            }

            int start = i;
            while (i + 1 < Size && lowFlags[i + 1])
            {
                i++;
            }

            int end = i;
            string LabelFor(int low) => isSuited ? GetCellLabel(highIdx, low) : GetCellLabel(low, highIdx);

            if (start == highIdx + 1 && end > start)
            {
                tokens.Add($"{prefix}{LabelFor(end)}+");
            }
            else if (end > start)
            {
                tokens.Add($"{prefix}{LabelFor(end)}-{LabelFor(start)}");
            }
            else
            {
                tokens.Add($"{prefix}{LabelFor(start)}");
            }

            i++;
        }
    }

    /// <summary>
    /// Returns all canonical starting combos belonging to the 13x13 cell at (row, col),
    /// ordered cleanly by descending suits (s, h, d, c) for both the high and low rank.
    /// </summary>
    public static IReadOnlyList<Combo> GetCellCombos(int row, int col)
    {
        if ((uint)row >= Size || (uint)col >= Size)
        {
            throw new ArgumentOutOfRangeException(nameof(row), "Matrix coordinates must be in [0, 12].");
        }

        ReadOnlySpan<Suit> suitsDesc = [Suit.Spades, Suit.Hearts, Suit.Diamonds, Suit.Clubs];

        if (row == col)
        {
            Rank rank = RanksDescending[row];
            var combos = new List<Combo>(6);
            for (int i = 0; i < suitsDesc.Length; i++)
            {
                for (int j = i + 1; j < suitsDesc.Length; j++)
                {
                    combos.Add(new Combo(new Card(rank, suitsDesc[i]), new Card(rank, suitsDesc[j])));
                }
            }

            return combos;
        }

        if (row < col)
        {
            Rank highRank = RanksDescending[row];
            Rank lowRank = RanksDescending[col];
            var combos = new List<Combo>(4);
            for (int i = 0; i < suitsDesc.Length; i++)
            {
                combos.Add(new Combo(new Card(highRank, suitsDesc[i]), new Card(lowRank, suitsDesc[i])));
            }

            return combos;
        }

        Rank offHigh = RanksDescending[col];
        Rank offLow = RanksDescending[row];
        var offCombos = new List<Combo>(12);
        for (int i = 0; i < suitsDesc.Length; i++)
        {
            for (int j = 0; j < suitsDesc.Length; j++)
            {
                if (i == j) continue;
                offCombos.Add(new Combo(new Card(offHigh, suitsDesc[i]), new Card(offLow, suitsDesc[j])));
            }
        }

        return offCombos;
    }

    /// <summary>
    /// Updates the weight of specific combos in <paramref name="range"/> without altering other combos in the same cell.
    /// </summary>
    public static HandRange SetCombosWeight(HandRange range, IEnumerable<Combo> combos, double weight)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(combos);
        if (double.IsNaN(weight) || weight < 0.0 || weight > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(weight));
        }

        var dict = new Dictionary<short, WeightedCombo>(range.Count + 12);
        foreach (var wc in range.Combos)
        {
            dict[wc.Combo.Id] = wc;
        }

        foreach (var combo in combos)
        {
            if (weight <= 0.0)
            {
                dict.Remove(combo.Id);
            }
            else
            {
                dict[combo.Id] = new WeightedCombo(combo, weight);
            }
        }

        return HandRange.FromCombos(dict.Values);
    }

    private static string FormatPercent(double weight)
    {
        double pct = weight * 100.0;
        return pct.ToString("0.##", CultureInfo.InvariantCulture) + "%";
    }
}
