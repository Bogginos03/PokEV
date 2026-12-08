using PokEV.Engine.Cards;
using PokEV.Engine.Evaluation;
using Xunit;

namespace PokEV.Engine.Tests;

public class HandEvaluatorTests
{
    [Fact]
    public void Evaluate_All9Categories_StrictlyOrdered()
    {
        var hands = new[]
        {
            HandEvaluator.Evaluate(Card.ParseCards("As Kd Qc Jh 9s")), // High Card
            HandEvaluator.Evaluate(Card.ParseCards("As Ad Qc Jh 9s")), // One Pair
            HandEvaluator.Evaluate(Card.ParseCards("As Ad Kc Kh 9s")), // Two Pair
            HandEvaluator.Evaluate(Card.ParseCards("2s 2d 2c Ah Ks")), // Trips
            HandEvaluator.Evaluate(Card.ParseCards("As 2d 3c 4h 5s")), // Wheel Straight
            HandEvaluator.Evaluate(Card.ParseCards("2s 3d 4c 5h 6s")), // 6-High Straight
            HandEvaluator.Evaluate(Card.ParseCards("2s 4s 6s 8s Ts")), // Flush
            HandEvaluator.Evaluate(Card.ParseCards("2s 2d 2c 3h 3s")), // Full House
            HandEvaluator.Evaluate(Card.ParseCards("2s 2d 2c 2h As")), // Quads
            HandEvaluator.Evaluate(Card.ParseCards("As 2s 3s 4s 5s")), // Steel Wheel Straight Flush
            HandEvaluator.Evaluate(Card.ParseCards("Ts Js Qs Ks As")), // Royal Flush
        };

        var expectedCategories = new[]
        {
            HandCategory.HighCard,
            HandCategory.OnePair,
            HandCategory.TwoPair,
            HandCategory.ThreeOfAKind,
            HandCategory.Straight,
            HandCategory.Straight,
            HandCategory.Flush,
            HandCategory.FullHouse,
            HandCategory.FourOfAKind,
            HandCategory.StraightFlush,
            HandCategory.StraightFlush
        };

        for (int i = 0; i < hands.Length; i++)
        {
            Assert.Equal(expectedCategories[i], hands[i].Category);
            if (i > 0)
            {
                Assert.True(hands[i] > hands[i - 1], $"Expected hand[{i}] ({hands[i]}) > hand[{i - 1}] ({hands[i - 1]})");
            }
        }
    }

    [Fact]
    public void Evaluate6And7_EdgeCases_PickBestFiveCards()
    {
        // 3 pairs in 7 cards: AA KK QQ 2 -> AAKKQ beats AAKKJ
        var threePairsQueenKicker = HandEvaluator.Evaluate(Card.ParseCards("As Ad Ks Kd Qs Qd 2c"));
        var twoPairsJackKicker = HandEvaluator.Evaluate(Card.ParseCards("Ah Ac Kh Kc Jh 9d 4c"));
        Assert.Equal(HandCategory.TwoPair, threePairsQueenKicker.Category);
        Assert.True(threePairsQueenKicker > twoPairsJackKicker);

        // 2 trips in 7 cards: AAA KKK 2 -> AAAKK beats AAAQQ
        var twoTrips = HandEvaluator.Evaluate(Card.ParseCards("As Ad Ac Ks Kd Kc 2h"));
        var acesOverQueens = HandEvaluator.Evaluate(Card.ParseCards("Ah As Ad Qs Qd 9c 4c"));
        Assert.Equal(HandCategory.FullHouse, twoTrips.Category);
        Assert.True(twoTrips > acesOverQueens);

        // 6-card flush ignores higher offsuit card and picks top 5 suited
        var flush6 = HandEvaluator.Evaluate(Card.ParseCards("Ah Ks Qs Js 9s 7s"));
        var exact5Flush = HandEvaluator.Evaluate(Card.ParseCards("Ks Qs Js 9s 7s"));
        Assert.Equal(HandCategory.Flush, flush6.Category);
        Assert.Equal(exact5Flush, flush6);

        // 7-card hand with both flush and higher non-flush straight is only a Flush (not Straight Flush)
        var flushAndOffsuitStraight = HandEvaluator.Evaluate(Card.ParseCards("As Ks Qs Js 8s Th 9d"));
        Assert.Equal(HandCategory.Flush, flushAndOffsuitStraight.Category);

        // 6-card A-2-3-4-5-6 evaluates as 6-high straight, not wheel
        var sixHighStraight = HandEvaluator.Evaluate(Card.ParseCards("As 2d 3c 4h 5s 6d"));
        var wheel = HandEvaluator.Evaluate(Card.ParseCards("Ac 2h 3s 4d 5c 9h"));
        Assert.Equal(HandCategory.Straight, sixHighStraight.Category);
        Assert.True(sixHighStraight > wheel);
    }

    [Fact]
    public void Evaluate5_Exhaustive2598960Hands_MatchesExactPokerCategoryFrequencies()
    {
        Span<int> counts = stackalloc int[9];

        for (int c0 = 0; c0 < 48; c0++)
        {
            ulong m0 = 1UL << c0;
            for (int c1 = c0 + 1; c1 < 49; c1++)
            {
                ulong m1 = m0 | (1UL << c1);
                for (int c2 = c1 + 1; c2 < 50; c2++)
                {
                    ulong m2 = m1 | (1UL << c2);
                    for (int c3 = c2 + 1; c3 < 51; c3++)
                    {
                        ulong m3 = m2 | (1UL << c3);
                        for (int c4 = c3 + 1; c4 < 52; c4++)
                        {
                            int score = HandEvaluator.EvaluateMaskUnchecked(m3 | (1UL << c4));
                            counts[score >> HandEvaluation.CategoryShift]++;
                        }
                    }
                }
            }
        }

        Assert.Equal(1_302_540, counts[(int)HandCategory.HighCard]);
        Assert.Equal(1_098_240, counts[(int)HandCategory.OnePair]);
        Assert.Equal(123_552, counts[(int)HandCategory.TwoPair]);
        Assert.Equal(54_912, counts[(int)HandCategory.ThreeOfAKind]);
        Assert.Equal(10_200, counts[(int)HandCategory.Straight]);
        Assert.Equal(5_108, counts[(int)HandCategory.Flush]);
        Assert.Equal(3_744, counts[(int)HandCategory.FullHouse]);
        Assert.Equal(624, counts[(int)HandCategory.FourOfAKind]);
        Assert.Equal(40, counts[(int)HandCategory.StraightFlush]);
    }

    [Fact]
    public void Evaluate6And7_RandomHands_MatchMaxOverFiveCardSubsets()
    {
        var rng = new Random(12345);
        Span<int> deck = stackalloc int[52];
        for (int i = 0; i < 52; i++) deck[i] = i;

        Span<Card> hand6 = stackalloc Card[6];
        Span<Card> hand7 = stackalloc Card[7];
        Span<Card> sub5 = stackalloc Card[5];

        for (int trial = 0; trial < 2500; trial++)
        {
            for (int i = 0; i < 7; i++)
            {
                int pick = i + rng.Next(52 - i);
                (deck[i], deck[pick]) = (deck[pick], deck[i]);
                hand7[i] = new Card(deck[i]);
                if (i < 6) hand6[i] = hand7[i];
            }

            // Verify 6-card evaluation == max of C(6, 5) = 6 five-card hands
            var eval6 = HandEvaluator.Evaluate(hand6);
            int max6 = 0;
            for (int skip = 0; skip < 6; skip++)
            {
                int w = 0;
                for (int i = 0; i < 6; i++)
                {
                    if (i != skip) sub5[w++] = hand6[i];
                }

                max6 = Math.Max(max6, HandEvaluator.Evaluate(sub5).Score);
            }
            Assert.Equal(max6, eval6.Score);

            // Verify 7-card evaluation == max of C(7, 5) = 21 five-card hands
            var eval7 = HandEvaluator.Evaluate(hand7);
            int max7 = 0;
            for (int s1 = 0; s1 < 6; s1++)
            {
                for (int s2 = s1 + 1; s2 < 7; s2++)
                {
                    int w = 0;
                    for (int i = 0; i < 7; i++)
                    {
                        if (i != s1 && i != s2) sub5[w++] = hand7[i];
                    }

                    max7 = Math.Max(max7, HandEvaluator.Evaluate(sub5).Score);
                }
            }
            Assert.Equal(max7, eval7.Score);
        }
    }
}
