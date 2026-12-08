using System.Runtime.CompilerServices;
using PokEV.Engine.Cards;

namespace PokEV.Engine.Combos;

/// <summary>
/// Canonical two-card starting hand (hole cards).
/// Card1 always has the higher card index (0..51) and Card2 has the lower index.
/// Maps bijectively to a canonical ID in [0, 1325].
/// </summary>
public readonly record struct Combo : IComparable<Combo>
{
    public const int TotalCombos = 1326; // C(52, 2)

    private static readonly Combo[] AllCombosCache = BuildAllCombos();

    public Card Card1 { get; }
    public Card Card2 { get; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Combo(Card a, Card b)
    {
        if (a.Index == b.Index)
        {
            throw new ArgumentException($"A combo cannot contain duplicate card '{a}'.");
        }

        if (a.Index > b.Index)
        {
            Card1 = a;
            Card2 = b;
        }
        else
        {
            Card1 = b;
            Card2 = a;
        }
    }

    public static ReadOnlySpan<Combo> All => AllCombosCache;

    /// <summary>
    /// Bijective canonical ID in [0, 1325].
    /// </summary>
    public short Id
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (short)((Card1.Index * (Card1.Index - 1)) / 2 + Card2.Index);
    }

    public ulong RawMask
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Card1.Mask | Card2.Mask;
    }

    public CardMask Mask
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => new(RawMask);
    }

    public bool IsPair
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Card1.Rank == Card2.Rank;
    }

    public bool IsSuited
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Card1.Suit == Card2.Suit;
    }

    public bool IsOffsuit
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Card1.Rank != Card2.Rank && Card1.Suit != Card2.Suit;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Overlaps(ulong mask) => (RawMask & mask) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Overlaps(CardMask mask) => (RawMask & mask.Bits) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Overlaps(Combo other) => (RawMask & other.RawMask) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Combo FromId(int id)
    {
        if ((uint)id >= TotalCombos)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "Combo ID must be in [0, 1325].");
        }

        return AllCombosCache[id];
    }

    public static bool TryParse(ReadOnlySpan<char> text, out Combo combo)
    {
        text = text.Trim();
        if (text.Length == 4)
        {
            if (Card.TryParse(text.Slice(0, 2), out var c1) &&
                Card.TryParse(text.Slice(2, 2), out var c2) &&
                c1.Index != c2.Index)
            {
                combo = new Combo(c1, c2);
                return true;
            }
        }
        else if (text.Length == 5 && text[2] == ' ')
        {
            if (Card.TryParse(text.Slice(0, 2), out var c1) &&
                Card.TryParse(text.Slice(3, 2), out var c2) &&
                c1.Index != c2.Index)
            {
                combo = new Combo(c1, c2);
                return true;
            }
        }

        combo = default;
        return false;
    }

    public static Combo Parse(ReadOnlySpan<char> text)
    {
        if (!TryParse(text, out var combo))
        {
            throw new FormatException($"Invalid combo notation: '{text.ToString()}'.");
        }

        return combo;
    }

    public int CompareTo(Combo other) => Id.CompareTo(other.Id);

    public override string ToString() => $"{Card1}{Card2}";

    private static Combo[] BuildAllCombos()
    {
        var combos = new Combo[TotalCombos];
        int idx = 0;
        for (int high = 1; high < Card.DeckSize; high++)
        {
            var c1 = Card.FromIndexUnsafe(high);
            for (int low = 0; low < high; low++)
            {
                combos[idx++] = new Combo(c1, Card.FromIndexUnsafe(low));
            }
        }

        return combos;
    }
}
