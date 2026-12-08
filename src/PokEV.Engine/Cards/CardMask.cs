using System.Numerics;
using System.Runtime.CompilerServices;

namespace PokEV.Engine.Cards;

/// <summary>
/// 64-bit bitmask representing a subset of the 52-card deck for O(1) card removal and overlap checks.
/// </summary>
public readonly record struct CardMask
{
    public const ulong AllCardsBits = (1UL << Card.DeckSize) - 1UL;

    public ulong Bits { get; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CardMask(ulong bits)
    {
        Bits = bits & AllCardsBits;
    }

    public static CardMask Empty => default;

    public static CardMask All => new(AllCardsBits);

    public int Count
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => BitOperations.PopCount(Bits);
    }

    public bool IsEmpty
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Bits == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(Card card) => (Bits & card.Mask) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Overlaps(CardMask other) => (Bits & other.Bits) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CardMask Add(Card card) => new(Bits | card.Mask);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CardMask Remove(Card card) => new(Bits & ~card.Mask);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CardMask FromCards(Card[] cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        return FromCards(cards.AsSpan());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CardMask FromCards(ReadOnlySpan<Card> cards)
    {
        ulong bits = 0;
        for (int i = 0; i < cards.Length; i++)
        {
            ulong mask = cards[i].Mask;
            if ((bits & mask) != 0)
            {
                throw new ArgumentException($"Duplicate card '{cards[i]}' in card set.", nameof(cards));
            }

            bits |= mask;
        }

        return new CardMask(bits);
    }

    public static CardMask FromCards(IEnumerable<Card> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);

        ulong bits = 0;
        foreach (var card in cards)
        {
            ulong mask = card.Mask;
            if ((bits & mask) != 0)
            {
                throw new ArgumentException($"Duplicate card '{card}' in card set.", nameof(cards));
            }

            bits |= mask;
        }

        return new CardMask(bits);
    }

    /// <summary>
    /// Writes all cards present in this mask (ordered by card index) into <paramref name="destination"/>.
    /// </summary>
    public int CopyCardsTo(Span<Card> destination)
    {
        ulong remaining = Bits;
        int count = 0;
        while (remaining != 0)
        {
            int index = BitOperations.TrailingZeroCount(remaining);
            destination[count++] = Card.FromIndexUnsafe(index);
            remaining &= remaining - 1;
        }

        return count;
    }

    public Card[] ToArray()
    {
        var result = new Card[Count];
        CopyCardsTo(result);
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CardMask operator |(CardMask left, CardMask right) => new(left.Bits | right.Bits);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CardMask operator &(CardMask left, CardMask right) => new(left.Bits & right.Bits);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CardMask operator ~(CardMask mask) => new(~mask.Bits & AllCardsBits);
}
