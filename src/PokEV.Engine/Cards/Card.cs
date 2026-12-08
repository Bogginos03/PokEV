using System.Runtime.CompilerServices;

namespace PokEV.Engine.Cards;

/// <summary>
/// Compact value-type representation of a standard 52-card playing card.
/// Encoded as a single byte index in [0, 51]: index = rank * 4 + suit.
/// </summary>
public readonly record struct Card : IComparable<Card>
{
    public const int DeckSize = 52;
    public const int RankCount = 13;
    public const int SuitCount = 4;

    private static readonly char[] RankChars = ['2', '3', '4', '5', '6', '7', '8', '9', 'T', 'J', 'Q', 'K', 'A'];
    private static readonly char[] SuitChars = ['c', 'd', 'h', 's'];

    public byte Index { get; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Card(int index)
    {
        if ((uint)index >= DeckSize)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Card index must be between 0 and 51.");
        }

        Index = (byte)index;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Card(Rank rank, Suit suit)
    {
        if ((uint)rank >= RankCount)
        {
            throw new ArgumentOutOfRangeException(nameof(rank), rank, "Invalid card rank.");
        }

        if ((uint)suit >= SuitCount)
        {
            throw new ArgumentOutOfRangeException(nameof(suit), suit, "Invalid card suit.");
        }

        Index = (byte)(((int)rank << 2) | (int)suit);
    }

    public Rank Rank
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Rank)(Index >> 2);
    }

    public Suit Suit
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Suit)(Index & 3);
    }

    /// <summary>
    /// Single-bit 64-bit mask representing this card (1UL &lt;&lt; Index).
    /// </summary>
    public ulong Mask
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => 1UL << Index;
    }

    /// <summary>
    /// 13-bit rank bit (1u &lt;&lt; (int)Rank).
    /// </summary>
    public uint RankBit
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => 1u << (Index >> 2);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Card FromIndexUnsafe(int index) => new((byte)index, skipValidation: true);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Card(byte index, bool skipValidation)
    {
        _ = skipValidation;
        Index = index;
    }

    public static bool TryParseRank(char c, out Rank rank)
    {
        switch (char.ToUpperInvariant(c))
        {
            case '2': rank = Rank.Two; return true;
            case '3': rank = Rank.Three; return true;
            case '4': rank = Rank.Four; return true;
            case '5': rank = Rank.Five; return true;
            case '6': rank = Rank.Six; return true;
            case '7': rank = Rank.Seven; return true;
            case '8': rank = Rank.Eight; return true;
            case '9': rank = Rank.Nine; return true;
            case 'T': rank = Rank.Ten; return true;
            case 'J': rank = Rank.Jack; return true;
            case 'Q': rank = Rank.Queen; return true;
            case 'K': rank = Rank.King; return true;
            case 'A': rank = Rank.Ace; return true;
            default: rank = default; return false;
        }
    }

    public static bool TryParseSuit(char c, out Suit suit)
    {
        switch (char.ToLowerInvariant(c))
        {
            case 'c': suit = Suit.Clubs; return true;
            case 'd': suit = Suit.Diamonds; return true;
            case 'h': suit = Suit.Hearts; return true;
            case 's': suit = Suit.Spades; return true;
            default: suit = default; return false;
        }
    }

    public static char RankToChar(Rank rank) => RankChars[(int)rank];

    public static char SuitToChar(Suit suit) => SuitChars[(int)suit];

    public static bool TryParse(ReadOnlySpan<char> text, out Card card)
    {
        text = text.Trim();
        if (text.Length != 2 ||
            !TryParseRank(text[0], out var rank) ||
            !TryParseSuit(text[1], out var suit))
        {
            card = default;
            return false;
        }

        card = new Card(rank, suit);
        return true;
    }

    public static Card Parse(ReadOnlySpan<char> text)
    {
        if (!TryParse(text, out var card))
        {
            throw new FormatException($"Invalid card notation: '{text.ToString()}'.");
        }

        return card;
    }

    /// <summary>
    /// Parses a board or card list such as "Jh Th 2c", "JhTh2c", or "Jh,Th,2c".
    /// </summary>
    public static Card[] ParseCards(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var cards = new List<Card>(7);
        var seen = 0UL;
        var span = text.AsSpan();
        int i = 0;

        while (i < span.Length)
        {
            char c = span[i];
            if (char.IsWhiteSpace(c) || c == ',' || c == ';')
            {
                i++;
                continue;
            }

            if (i + 1 >= span.Length)
            {
                throw new FormatException($"Incomplete card token in '{text}'.");
            }

            var card = Parse(span.Slice(i, 2));
            if ((seen & card.Mask) != 0)
            {
                throw new FormatException($"Duplicate card '{card}' in '{text}'.");
            }

            seen |= card.Mask;
            cards.Add(card);
            i += 2;
        }

        return [.. cards];
    }

    public int CompareTo(Card other) => Index.CompareTo(other.Index);

    public override string ToString() => string.Create(2, Index, static (chars, idx) =>
    {
        chars[0] = RankChars[idx >> 2];
        chars[1] = SuitChars[idx & 3];
    });
}
