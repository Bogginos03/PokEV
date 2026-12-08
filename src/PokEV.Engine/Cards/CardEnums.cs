namespace PokEV.Engine.Cards;

/// <summary>
/// Represents the rank of a standard playing card from Two (0) to Ace (12).
/// </summary>
public enum Rank : byte
{
    Two = 0,
    Three = 1,
    Four = 2,
    Five = 3,
    Six = 4,
    Seven = 5,
    Eight = 6,
    Nine = 7,
    Ten = 8,
    Jack = 9,
    Queen = 10,
    King = 11,
    Ace = 12
}

/// <summary>
/// Represents the suit of a standard playing card.
/// </summary>
public enum Suit : byte
{
    Clubs = 0,
    Diamonds = 1,
    Hearts = 2,
    Spades = 3
}
