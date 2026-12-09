using System.Windows.Media;
using PokEV.Engine.Cards;

namespace PokEV.Desktop.ViewModels;

/// <summary>
/// Clean light-mode card tile representation for Flop / Turn / River slots.
/// </summary>
public sealed class BoardCardSlotViewModel
{
    private static readonly SolidColorBrush SpadesBrush = CreateBrush(0x0F, 0x17, 0x2A);
    private static readonly SolidColorBrush HeartsBrush = CreateBrush(0xDC, 0x26, 0x26);
    private static readonly SolidColorBrush DiamondsBrush = CreateBrush(0x25, 0x63, 0xEB);
    private static readonly SolidColorBrush ClubsBrush = CreateBrush(0x05, 0x96, 0x69);
    private static readonly SolidColorBrush EmptyBrush = CreateBrush(0x94, 0xA3, 0xB8);

    public BoardCardSlotViewModel(int slotIndex, Card? card)
    {
        CardValue = card;
        SlotLabel = slotIndex < 3 ? $"Flop {slotIndex + 1}" : (slotIndex == 3 ? "Turn" : "River");
        if (card is null)
        {
            HasCard = false;
            RankText = "·";
            SuitSymbol = string.Empty;
            SuitBrush = EmptyBrush;
        }
        else
        {
            var c = card.Value;
            HasCard = true;
            RankText = Card.RankToChar(c.Rank).ToString();
            SuitSymbol = c.Suit switch
            {
                Suit.Spades => "♠",
                Suit.Hearts => "♥",
                Suit.Diamonds => "♦",
                _ => "♣"
            };
            SuitBrush = c.Suit switch
            {
                Suit.Hearts => HeartsBrush,
                Suit.Diamonds => DiamondsBrush,
                Suit.Clubs => ClubsBrush,
                _ => SpadesBrush
            };
        }
    }

    public Card? CardValue { get; }
    public string SlotLabel { get; }
    public bool HasCard { get; }
    public string RankText { get; }
    public string SuitSymbol { get; }
    public SolidColorBrush SuitBrush { get; }

    public static BoardCardSlotViewModel[] BuildDynamicCards(string? text, int maxCards = 6)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        Card[] cards;
        try
        {
            cards = Card.ParseCards(text);
        }
        catch
        {
            return [];
        }

        int count = Math.Min(cards.Length, maxCards);
        var result = new BoardCardSlotViewModel[count];
        for (int i = 0; i < count; i++)
        {
            result[i] = new BoardCardSlotViewModel(i, cards[i]);
        }

        return result;
    }

    public static BoardCardSlotViewModel[] BuildSlots(string? boardText)
    {
        var result = new BoardCardSlotViewModel[5];
        Card[] cards;
        try
        {
            cards = Card.ParseCards(boardText);
        }
        catch
        {
            cards = [];
        }

        for (int i = 0; i < 5; i++)
        {
            result[i] = new BoardCardSlotViewModel(i, i < cards.Length ? cards[i] : null);
        }

        return result;
    }

    private static SolidColorBrush CreateBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
