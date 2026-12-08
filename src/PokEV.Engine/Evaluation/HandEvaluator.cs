using System.Numerics;
using System.Runtime.CompilerServices;
using PokEV.Engine.Cards;
using PokEV.Engine.Combos;

namespace PokEV.Engine.Evaluation;

/// <summary>
/// Zero-allocation, bitmask-based 5-, 6-, and 7-card Texas Hold'em hand evaluator.
/// </summary>
public static class HandEvaluator
{
    private const int RankMaskSize = 1 << Card.RankCount; // 8192
    private const uint WheelMask = 0b1_0000_0000_1111u;   // A-2-3-4-5

    // 0 = no straight; 4 = 5-high (wheel) .. 13 = A-high (broadway)
    private static readonly byte[] StraightHighTable = BuildStraightHighTable();
    private static readonly ushort[] Top5MaskTable = BuildTopNMaskTable(5);
    private static readonly ushort[] Top3MaskTable = BuildTopNMaskTable(3);
    private static readonly ushort[] Top2MaskTable = BuildTopNMaskTable(2);

    /// <summary>
    /// Evaluates the best 5-card poker hand from 5, 6, or 7 cards.
    /// </summary>
    public static HandEvaluation Evaluate(ReadOnlySpan<Card> cards)
    {
        if (cards.Length is < 5 or > 7)
        {
            throw new ArgumentException($"Expected 5, 6, or 7 cards, got {cards.Length}.", nameof(cards));
        }

        ulong seen = 0;
        uint singles = 0, pairs = 0, trips = 0, quads = 0;
        uint s0 = 0, s1 = 0, s2 = 0, s3 = 0;

        for (int i = 0; i < cards.Length; i++)
        {
            int idx = cards[i].Index;
            ulong cardBit = 1UL << idx;
            if ((seen & cardBit) != 0)
            {
                throw new ArgumentException($"Duplicate card '{cards[i]}' in hand.", nameof(cards));
            }

            seen |= cardBit;
            uint rankBit = 1u << (idx >> 2);

            quads |= trips & rankBit;
            trips |= pairs & rankBit;
            pairs |= singles & rankBit;
            singles |= rankBit;

            switch (idx & 3)
            {
                case 0: s0 |= rankBit; break;
                case 1: s1 |= rankBit; break;
                case 2: s2 |= rankBit; break;
                default: s3 |= rankBit; break;
            }
        }

        return new HandEvaluation(EvaluateMasks(singles, pairs, trips, quads, s0, s1, s2, s3));
    }

    /// <summary>
    /// Evaluates the best 5-card poker hand from a CardMask containing 5, 6, or 7 cards.
    /// </summary>
    public static HandEvaluation Evaluate(CardMask mask)
    {
        int count = mask.Count;
        if (count is < 5 or > 7)
        {
            throw new ArgumentException($"Expected 5, 6, or 7 cards in mask, got {count}.", nameof(mask));
        }

        return new HandEvaluation(EvaluateMaskUnchecked(mask.Bits));
    }

    /// <summary>
    /// Evaluates a 7-card hand formed by hole cards plus a 5-card board mask without extra validation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Evaluate7ScoreUnchecked(Combo hole, ulong boardMask) =>
        EvaluateMaskUnchecked(hole.RawMask | boardMask);

    /// <summary>
    /// Evaluates 5, 6, or 7 cards packed into a 52-bit mask without card-count validation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int EvaluateMaskUnchecked(ulong cardBits)
    {
        uint singles = 0, pairs = 0, trips = 0, quads = 0;
        uint s0 = 0, s1 = 0, s2 = 0, s3 = 0;

        ulong remaining = cardBits;
        while (remaining != 0)
        {
            int idx = BitOperations.TrailingZeroCount(remaining);
            remaining &= remaining - 1;

            uint rankBit = 1u << (idx >> 2);
            quads |= trips & rankBit;
            trips |= pairs & rankBit;
            pairs |= singles & rankBit;
            singles |= rankBit;

            switch (idx & 3)
            {
                case 0: s0 |= rankBit; break;
                case 1: s1 |= rankBit; break;
                case 2: s2 |= rankBit; break;
                default: s3 |= rankBit; break;
            }
        }

        return EvaluateMasks(singles, pairs, trips, quads, s0, s1, s2, s3);
    }

    /// <summary>
    /// Fast 7-card evaluation from explicit card indices (0..51).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Evaluate7ScoreUnchecked(int c0, int c1, int c2, int c3, int c4, int c5, int c6)
    {
        uint singles = 0, pairs = 0, trips = 0, quads = 0;
        uint s0 = 0, s1 = 0, s2 = 0, s3 = 0;

        AccumulateCard(c0, ref singles, ref pairs, ref trips, ref quads, ref s0, ref s1, ref s2, ref s3);
        AccumulateCard(c1, ref singles, ref pairs, ref trips, ref quads, ref s0, ref s1, ref s2, ref s3);
        AccumulateCard(c2, ref singles, ref pairs, ref trips, ref quads, ref s0, ref s1, ref s2, ref s3);
        AccumulateCard(c3, ref singles, ref pairs, ref trips, ref quads, ref s0, ref s1, ref s2, ref s3);
        AccumulateCard(c4, ref singles, ref pairs, ref trips, ref quads, ref s0, ref s1, ref s2, ref s3);
        AccumulateCard(c5, ref singles, ref pairs, ref trips, ref quads, ref s0, ref s1, ref s2, ref s3);
        AccumulateCard(c6, ref singles, ref pairs, ref trips, ref quads, ref s0, ref s1, ref s2, ref s3);

        return EvaluateMasks(singles, pairs, trips, quads, s0, s1, s2, s3);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AccumulateCard(
        int idx,
        ref uint singles,
        ref uint pairs,
        ref uint trips,
        ref uint quads,
        ref uint s0,
        ref uint s1,
        ref uint s2,
        ref uint s3)
    {
        uint rankBit = 1u << (idx >> 2);
        quads |= trips & rankBit;
        trips |= pairs & rankBit;
        pairs |= singles & rankBit;
        singles |= rankBit;

        switch (idx & 3)
        {
            case 0: s0 |= rankBit; break;
            case 1: s1 |= rankBit; break;
            case 2: s2 |= rankBit; break;
            default: s3 |= rankBit; break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int EvaluateMasks(
        uint singles,
        uint pairs,
        uint trips,
        uint quads,
        uint s0,
        uint s1,
        uint s2,
        uint s3)
    {
        // 1. Check flush / straight flush (at most one suit can have >= 5 cards in <= 7 cards)
        uint flushMask = 0;
        if (BitOperations.PopCount(s0) >= 5) flushMask = s0;
        else if (BitOperations.PopCount(s1) >= 5) flushMask = s1;
        else if (BitOperations.PopCount(s2) >= 5) flushMask = s2;
        else if (BitOperations.PopCount(s3) >= 5) flushMask = s3;

        if (flushMask != 0)
        {
            int sfHigh = StraightHighTable[flushMask];
            if (sfHigh != 0)
            {
                return ((int)HandCategory.StraightFlush << HandEvaluation.CategoryShift) | sfHigh;
            }
        }

        // 2. Four of a kind
        if (quads != 0)
        {
            int quadRank = 31 - BitOperations.LeadingZeroCount(quads);
            int kicker = 31 - BitOperations.LeadingZeroCount(singles ^ quads);
            return ((int)HandCategory.FourOfAKind << HandEvaluation.CategoryShift) | (quadRank << 4) | kicker;
        }

        // 3. Full house
        if (trips != 0)
        {
            int tripRank = 31 - BitOperations.LeadingZeroCount(trips);
            uint remainingPairs = pairs ^ (1u << tripRank);
            if (remainingPairs != 0)
            {
                int pairRank = 31 - BitOperations.LeadingZeroCount(remainingPairs);
                return ((int)HandCategory.FullHouse << HandEvaluation.CategoryShift) | (tripRank << 4) | pairRank;
            }
        }

        // 4. Flush
        if (flushMask != 0)
        {
            return ((int)HandCategory.Flush << HandEvaluation.CategoryShift) | Top5MaskTable[flushMask];
        }

        // 5. Straight
        int straightHigh = StraightHighTable[singles];
        if (straightHigh != 0)
        {
            return ((int)HandCategory.Straight << HandEvaluation.CategoryShift) | straightHigh;
        }

        // 6. Three of a kind
        if (trips != 0)
        {
            int tripRank = 31 - BitOperations.LeadingZeroCount(trips);
            uint kickers = singles ^ trips;
            return ((int)HandCategory.ThreeOfAKind << HandEvaluation.CategoryShift) | (tripRank << 13) | Top2MaskTable[kickers];
        }

        // 7. Two pair
        int pairCount = BitOperations.PopCount(pairs);
        if (pairCount >= 2)
        {
            int highPair = 31 - BitOperations.LeadingZeroCount(pairs);
            int lowPair = 31 - BitOperations.LeadingZeroCount(pairs ^ (1u << highPair));
            uint kickerMask = singles ^ ((1u << highPair) | (1u << lowPair));
            int kicker = 31 - BitOperations.LeadingZeroCount(kickerMask);
            return ((int)HandCategory.TwoPair << HandEvaluation.CategoryShift) | (highPair << 8) | (lowPair << 4) | kicker;
        }

        // 8. One pair
        if (pairCount == 1)
        {
            int pairRank = 31 - BitOperations.LeadingZeroCount(pairs);
            uint kickers = singles ^ pairs;
            return ((int)HandCategory.OnePair << HandEvaluation.CategoryShift) | (pairRank << 13) | Top3MaskTable[kickers];
        }

        // 9. High card
        return Top5MaskTable[singles];
    }

    private static byte[] BuildStraightHighTable()
    {
        var table = new byte[RankMaskSize];
        for (uint mask = 0; mask < RankMaskSize; mask++)
        {
            byte high = 0;
            for (int top = (int)Rank.Ace; top >= (int)Rank.Six; top--)
            {
                uint window = 0b11111u << (top - 4);
                if ((mask & window) == window)
                {
                    high = (byte)(top + 1);
                    break;
                }
            }

            if (high == 0 && (mask & WheelMask) == WheelMask)
            {
                high = (byte)((int)Rank.Five + 1); // 5-high straight = 4
            }

            table[mask] = high;
        }

        return table;
    }

    private static ushort[] BuildTopNMaskTable(int n)
    {
        var table = new ushort[RankMaskSize];
        for (uint mask = 0; mask < RankMaskSize; mask++)
        {
            uint result = 0;
            int picked = 0;
            for (int bit = Card.RankCount - 1; bit >= 0 && picked < n; bit--)
            {
                uint b = 1u << bit;
                if ((mask & b) != 0)
                {
                    result |= b;
                    picked++;
                }
            }

            table[mask] = (ushort)result;
        }

        return table;
    }
}
