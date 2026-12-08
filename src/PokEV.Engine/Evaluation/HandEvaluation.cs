using System.Runtime.CompilerServices;

namespace PokEV.Engine.Evaluation;

/// <summary>
/// Comparable poker hand strength score. Higher Score always means a stronger 5-card hand.
/// </summary>
public readonly record struct HandEvaluation : IComparable<HandEvaluation>
{
    public const int CategoryShift = 20;

    public int Score { get; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public HandEvaluation(int score)
    {
        Score = score;
    }

    public HandCategory Category
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (HandCategory)(Score >> CategoryShift);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int CompareTo(HandEvaluation other) => Score.CompareTo(other.Score);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator >(HandEvaluation left, HandEvaluation right) => left.Score > right.Score;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator <(HandEvaluation left, HandEvaluation right) => left.Score < right.Score;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator >=(HandEvaluation left, HandEvaluation right) => left.Score >= right.Score;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator <=(HandEvaluation left, HandEvaluation right) => left.Score <= right.Score;

    public override string ToString() => $"{Category} (0x{Score:X6})";
}
