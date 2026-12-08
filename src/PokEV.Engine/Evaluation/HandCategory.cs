namespace PokEV.Engine.Evaluation;

/// <summary>
/// Standard 5-card poker hand categories ordered from weakest (0) to strongest (8).
/// </summary>
public enum HandCategory : byte
{
    HighCard = 0,
    OnePair = 1,
    TwoPair = 2,
    ThreeOfAKind = 3,
    Straight = 4,
    Flush = 5,
    FullHouse = 6,
    FourOfAKind = 7,
    StraightFlush = 8
}
