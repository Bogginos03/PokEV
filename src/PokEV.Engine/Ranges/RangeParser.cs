using System.Globalization;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;

namespace PokEV.Engine.Ranges;

/// <summary>
/// Parses standard poker range syntax (Equilab / Flopzilla / GTO style):
/// - Pairs: AA, TT+, 66-99
/// - Non-pairs: AK, AKs, AKo, AJs+, A9s-AJs, 54s-87s
/// - Specific combos: AhKs, Tc9c
/// - Weights: 50%:A5s, 0.5:A5s, A5s:50%, 50%:(TT+, AJs+)
/// - Wildcards: random, all, *
/// </summary>
public static class RangeParser
{
    private enum Suitedness : byte
    {
        Both = 0,
        Suited = 1,
        Offsuit = 2
    }

    private readonly record struct HandPattern(Rank High, Rank Low, Suitedness Suitedness, bool IsPair);

    public static HandRange Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return HandRange.Empty;
        }

        var weights = new double[Combo.TotalCombos];
        Array.Fill(weights, -1.0);

        ParseExpressionList(text.AsSpan(), currentWeight: 1.0, weights);

        var list = new List<WeightedCombo>();
        var allCombos = Combo.All;
        for (int id = 0; id < Combo.TotalCombos; id++)
        {
            if (weights[id] > 0.0)
            {
                list.Add(new WeightedCombo(allCombos[id], weights[id]));
            }
        }

        return HandRange.FromCombos(list);
    }

    public static bool TryParse(string? text, out HandRange? range)
    {
        try
        {
            range = Parse(text);
            return true;
        }
        catch (RangeParseException)
        {
            range = null;
            return false;
        }
    }

    private static void ParseExpressionList(ReadOnlySpan<char> input, double currentWeight, double[] weights)
    {
        int i = 0;
        while (i < input.Length)
        {
            // Skip separators and whitespace
            while (i < input.Length && IsSeparator(input[i]))
            {
                i++;
            }

            if (i >= input.Length)
            {
                break;
            }

            int start = i;
            int depth = 0;
            while (i < input.Length)
            {
                char c = input[i];
                if (c == '(')
                {
                    depth++;
                }
                else if (c == ')')
                {
                    depth--;
                    if (depth < 0)
                    {
                        throw new RangeParseException($"Unmatched ')' in range '{input.ToString()}'.");
                    }
                }
                else if (depth == 0 && IsSeparator(c))
                {
                    break;
                }

                i++;
            }

            if (depth != 0)
            {
                throw new RangeParseException($"Unclosed '(' in range '{input.ToString()}'.");
            }

            var token = input.Slice(start, i - start).Trim();
            if (!token.IsEmpty)
            {
                ParseWeightedToken(token, currentWeight, weights);
            }
        }
    }

    private static bool IsSeparator(char c) => c == ',' || c == ';' || char.IsWhiteSpace(c);

    private static void ParseWeightedToken(ReadOnlySpan<char> token, double parentWeight, double[] weights)
    {
        // Split on top-level ':' (outside parentheses)
        int colonIndex = FindTopLevelColon(token);
        if (colonIndex >= 0)
        {
            var left = token.Slice(0, colonIndex).Trim();
            var right = token.Slice(colonIndex + 1).Trim();

            if (left.IsEmpty || right.IsEmpty)
            {
                throw new RangeParseException($"Invalid weighted token '{token.ToString()}'.");
            }

            // Determine whether weight is prefix (50%:A5s) or suffix (A5s:50%)
            bool leftIsWeight = TryParseWeight(left, out double leftWeight);
            bool rightIsWeight = TryParseWeight(right, out double rightWeight);

            if (leftIsWeight && !rightIsWeight)
            {
                ParseTargetExpression(right, parentWeight * leftWeight, weights);
                return;
            }

            if (rightIsWeight && !leftIsWeight)
            {
                ParseTargetExpression(left, parentWeight * rightWeight, weights);
                return;
            }

            if (leftIsWeight && rightIsWeight)
            {
                bool leftExplicit = HasExplicitWeightMarker(left);
                bool rightExplicit = HasExplicitWeightMarker(right);
                bool leftPair = IsNumericPair(left);
                bool rightPair = IsNumericPair(right);

                if (right.Equals("100%", StringComparison.Ordinal) && (!rightPair || leftExplicit))
                {
                    ParseTargetExpression(right, parentWeight * leftWeight, weights);
                    return;
                }

                if (leftExplicit && !rightExplicit)
                {
                    ParseTargetExpression(right, parentWeight * leftWeight, weights);
                    return;
                }

                if (rightExplicit && !leftExplicit)
                {
                    ParseTargetExpression(left, parentWeight * rightWeight, weights);
                    return;
                }

                if (!leftPair && rightPair)
                {
                    ParseTargetExpression(right, parentWeight * leftWeight, weights);
                    return;
                }

                if (leftPair && !rightPair)
                {
                    ParseTargetExpression(left, parentWeight * rightWeight, weights);
                    return;
                }

                throw new RangeParseException($"Ambiguous weighted token '{token.ToString()}'.");
            }

            throw new RangeParseException($"Invalid weight in token '{token.ToString()}'.");
        }

        ParseTargetExpression(token, parentWeight, weights);
    }

    private static bool HasExplicitWeightMarker(ReadOnlySpan<char> text) =>
        text.IndexOf('%') >= 0 || text.IndexOf('.') >= 0;

    private static bool IsNumericPair(ReadOnlySpan<char> text) =>
        text.Length == 2 && text[0] == text[1] && text[0] is >= '2' and <= '9';

    private static int FindTopLevelColon(ReadOnlySpan<char> token)
    {
        int depth = 0;
        int colonIndex = -1;
        for (int i = 0; i < token.Length; i++)
        {
            char c = token[i];
            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
            }
            else if (c == ':' && depth == 0)
            {
                if (colonIndex >= 0)
                {
                    throw new RangeParseException($"Multiple ':' separators in token '{token.ToString()}'.");
                }

                colonIndex = i;
            }
        }

        return colonIndex;
    }

    private static void ParseTargetExpression(ReadOnlySpan<char> expr, double weight, double[] weights)
    {
        expr = expr.Trim();
        if (expr.Length >= 2 && expr[0] == '(' && expr[^1] == ')')
        {
            ParseExpressionList(expr.Slice(1, expr.Length - 2), weight, weights);
            return;
        }

        ParseHandToken(expr, weight, weights);
    }

    private static bool TryParseWeight(ReadOnlySpan<char> text, out double weight)
    {
        text = text.Trim();
        if (text.IsEmpty)
        {
            weight = 0;
            return false;
        }

        bool hasPercent = text[^1] == '%';
        var numSpan = hasPercent ? text.Slice(0, text.Length - 1).Trim() : text;

        if (!double.TryParse(numSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
        {
            weight = 0;
            return false;
        }

        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
        {
            throw new RangeParseException($"Weight '{text.ToString()}' must be non-negative.");
        }

        if (hasPercent)
        {
            if (value > 100.0)
            {
                throw new RangeParseException($"Percentage weight '{text.ToString()}' cannot exceed 100%.");
            }

            weight = value / 100.0;
            return true;
        }

        if (value <= 1.0)
        {
            weight = value;
            return true;
        }

        if (value <= 100.0)
        {
            weight = value / 100.0;
            return true;
        }

        throw new RangeParseException($"Weight '{text.ToString()}' exceeds maximum (1.0 or 100%).");
    }

    private static void ParseHandToken(ReadOnlySpan<char> token, double weight, double[] weights)
    {
        // Wildcard full range
        if (token.Equals("random", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("all", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("*", StringComparison.Ordinal) ||
            token.Equals("100%", StringComparison.Ordinal))
        {
            for (int id = 0; id < Combo.TotalCombos; id++)
            {
                weights[id] = weight;
            }
            return;
        }

        // Exact 2-card combo (e.g. AhKs)
        if (Combo.TryParse(token, out var exactCombo))
        {
            weights[exactCombo.Id] = weight;
            return;
        }

        // Reject malformed 4-char exact combo attempt (e.g. AhAh)
        if (token.Length == 4 &&
            Card.TryParse(token.Slice(0, 2), out var c1) &&
            Card.TryParse(token.Slice(2, 2), out var c2))
        {
            if (c1.Index == c2.Index)
            {
                throw new RangeParseException($"Duplicate card in combo '{token.ToString()}'.");
            }
        }

        // Dash range: A-B
        int dashIndex = token.IndexOf('-');
        if (dashIndex >= 0)
        {
            if (dashIndex == 0 || dashIndex == token.Length - 1 || token.Slice(dashIndex + 1).IndexOf('-') >= 0)
            {
                throw new RangeParseException($"Invalid dash range '{token.ToString()}'.");
            }

            var leftSpan = token.Slice(0, dashIndex).Trim();
            var rightSpan = token.Slice(dashIndex + 1).Trim();

            var left = ParseHandPattern(leftSpan);
            var right = ParseHandPattern(rightSpan);
            ExpandDashRange(left, right, token, weight, weights);
            return;
        }

        // Plus range: X+
        if (token[^1] == '+')
        {
            var baseSpan = token.Slice(0, token.Length - 1).Trim();
            var pattern = ParseHandPattern(baseSpan);
            ExpandPlusRange(pattern, weight, weights);
            return;
        }

        // Single pattern: AA, AK, AKs, AKo
        var single = ParseHandPattern(token);
        AddPatternCombos(single.High, single.Low, single.Suitedness, weight, weights);
    }

    private static HandPattern ParseHandPattern(ReadOnlySpan<char> token)
    {
        if (token.Length is < 2 or > 3)
        {
            throw new RangeParseException($"Invalid hand token '{token.ToString()}'.");
        }

        if (!Card.TryParseRank(token[0], out var r1) || !Card.TryParseRank(token[1], out var r2))
        {
            throw new RangeParseException($"Invalid rank in hand token '{token.ToString()}'.");
        }

        if (r1 == r2)
        {
            if (token.Length == 3)
            {
                throw new RangeParseException($"Pocket pair '{token.ToString()}' cannot have a suited/offsuit modifier.");
            }

            return new HandPattern(r1, r2, Suitedness.Both, IsPair: true);
        }

        Suitedness suitedness = Suitedness.Both;
        if (token.Length == 3)
        {
            switch (char.ToLowerInvariant(token[2]))
            {
                case 's':
                    suitedness = Suitedness.Suited;
                    break;
                case 'o':
                    suitedness = Suitedness.Offsuit;
                    break;
                default:
                    throw new RangeParseException($"Invalid suitedness modifier '{token[2]}' in '{token.ToString()}'. Expected 's' or 'o'.");
            }
        }

        var high = r1 > r2 ? r1 : r2;
        var low = r1 > r2 ? r2 : r1;
        return new HandPattern(high, low, suitedness, IsPair: false);
    }

    private static void ExpandPlusRange(HandPattern pattern, double weight, double[] weights)
    {
        if (pattern.IsPair)
        {
            for (int r = (int)pattern.High; r <= (int)Rank.Ace; r++)
            {
                AddPairCombos((Rank)r, weight, weights);
            }
            return;
        }

        // Standard notation: AJs+ -> AJs, AQs, AKs (high rank stays fixed, low rank goes up to high - 1)
        for (int low = (int)pattern.Low; low < (int)pattern.High; low++)
        {
            AddPatternCombos(pattern.High, (Rank)low, pattern.Suitedness, weight, weights);
        }
    }

    private static void ExpandDashRange(
        HandPattern left,
        HandPattern right,
        ReadOnlySpan<char> fullToken,
        double weight,
        double[] weights)
    {
        if (left.IsPair && right.IsPair)
        {
            int minR = Math.Min((int)left.High, (int)right.High);
            int maxR = Math.Max((int)left.High, (int)right.High);
            for (int r = minR; r <= maxR; r++)
            {
                AddPairCombos((Rank)r, weight, weights);
            }
            return;
        }

        if (left.IsPair != right.IsPair || left.Suitedness != right.Suitedness)
        {
            throw new RangeParseException($"Incompatible endpoints in dash range '{fullToken.ToString()}'.");
        }

        // Case 1: Same high card (e.g., A9s-AJs)
        if (left.High == right.High)
        {
            int minLow = Math.Min((int)left.Low, (int)right.Low);
            int maxLow = Math.Max((int)left.Low, (int)right.Low);
            for (int low = minLow; low <= maxLow; low++)
            {
                AddPatternCombos(left.High, (Rank)low, left.Suitedness, weight, weights);
            }
            return;
        }

        // Case 2: Parallel connectors/gappers with equal gap (e.g., 54s-87s, 64o-97o)
        int leftGap = (int)left.High - (int)left.Low;
        int rightGap = (int)right.High - (int)right.Low;
        if (leftGap == rightGap)
        {
            int minHigh = Math.Min((int)left.High, (int)right.High);
            int maxHigh = Math.Max((int)left.High, (int)right.High);
            for (int high = minHigh; high <= maxHigh; high++)
            {
                AddPatternCombos((Rank)high, (Rank)(high - leftGap), left.Suitedness, weight, weights);
            }
            return;
        }

        throw new RangeParseException($"Invalid dash range '{fullToken.ToString()}': endpoints must share the high card or have the same rank gap.");
    }

    private static void AddPatternCombos(
        Rank high,
        Rank low,
        Suitedness suitedness,
        double weight,
        double[] weights)
    {
        if (high == low)
        {
            AddPairCombos(high, weight, weights);
            return;
        }

        if (suitedness is Suitedness.Both or Suitedness.Suited)
        {
            for (int s = 0; s < Card.SuitCount; s++)
            {
                var combo = new Combo(new Card(high, (Suit)s), new Card(low, (Suit)s));
                weights[combo.Id] = weight;
            }
        }

        if (suitedness is Suitedness.Both or Suitedness.Offsuit)
        {
            for (int s1 = 0; s1 < Card.SuitCount; s1++)
            {
                for (int s2 = 0; s2 < Card.SuitCount; s2++)
                {
                    if (s1 == s2)
                    {
                        continue;
                    }

                    var combo = new Combo(new Card(high, (Suit)s1), new Card(low, (Suit)s2));
                    weights[combo.Id] = weight;
                }
            }
        }
    }

    private static void AddPairCombos(Rank rank, double weight, double[] weights)
    {
        for (int s1 = 1; s1 < Card.SuitCount; s1++)
        {
            for (int s2 = 0; s2 < s1; s2++)
            {
                var combo = new Combo(new Card(rank, (Suit)s1), new Card(rank, (Suit)s2));
                weights[combo.Id] = weight;
            }
        }
    }
}
