using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Ranges;
using Xunit;

namespace PokEV.Engine.Tests;

public class CardAndComboTests
{
    [Fact]
    public void Card_RoundTripsAll52Cards()
    {
        var seen = new HashSet<string>();
        for (int idx = 0; idx < Card.DeckSize; idx++)
        {
            var card = new Card(idx);
            string text = card.ToString();
            Assert.True(seen.Add(text), $"Duplicate card text {text}");
            var parsed = Card.Parse(text);
            Assert.Equal(card, parsed);
            Assert.Equal(1UL << idx, card.Mask);
        }

        Assert.Equal(52, seen.Count);
    }

    [Fact]
    public void Card_ParseCards_RejectsDuplicates()
    {
        var cards = Card.ParseCards("Jh Th 2c");
        Assert.Equal(3, cards.Length);
        Assert.Equal(new Card(Rank.Jack, Suit.Hearts), cards[0]);
        Assert.Equal(new Card(Rank.Ten, Suit.Hearts), cards[1]);
        Assert.Equal(new Card(Rank.Two, Suit.Clubs), cards[2]);

        Assert.Throws<FormatException>(() => Card.ParseCards("JhThJh"));
    }

    [Fact]
    public void Combo_CanonicalOrderAndBijectiveIds()
    {
        var c1 = Combo.Parse("AhKs");
        var c2 = Combo.Parse("KsAh");
        Assert.Equal(c1, c2);
        Assert.Equal(c1.Id, c2.Id);
        Assert.False(c1.IsPair);
        Assert.False(c1.IsSuited);
        Assert.True(c1.IsOffsuit);

        var ids = new HashSet<short>();
        foreach (var combo in Combo.All)
        {
            Assert.True(ids.Add(combo.Id));
            Assert.Equal(combo, Combo.FromId(combo.Id));
            Assert.Equal(2, new CardMask(combo.RawMask).Count);
        }

        Assert.Equal(1326, ids.Count);
    }

    [Fact]
    public void HandRange_ApplyCardRemoval_UpdatesCountAndWeights()
    {
        var range = RangeParser.Parse("AA, 50%:A5s");
        Assert.Equal(10, range.Count); // 6 AA + 4 A5s
        Assert.Equal(8.0, range.TotalWeight, precision: 9);

        var dead = CardMask.FromCards([Card.Parse("As")]);
        var filtered = range.ApplyCardRemoval(dead);

        // AA loses 3 combos with As -> 3 remaining (weight 1.0 each)
        // A5s loses As5s -> 3 remaining (weight 0.5 each)
        Assert.Equal(6, filtered.Count);
        Assert.Equal(4.5, filtered.TotalWeight, precision: 9);
        Assert.Equal(0.0, filtered.GetWeight(Combo.Parse("AsAh")));
        Assert.Equal(1.0, filtered.GetWeight(Combo.Parse("AhAd")));
        Assert.Equal(0.5, filtered.GetWeight(Combo.Parse("Ah5h")));
    }
}
