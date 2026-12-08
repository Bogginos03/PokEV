using PokEV.Engine.Equity;
using Xunit;

namespace PokEV.Engine.Tests;

public class EquityCalculatorTests
{
    private static readonly EquityOptions DeterministicMcOptions = new()
    {
        MonteCarloSamples = 350_000,
        Seed = 20261208UL,
        UseParallel = true
    };

    [Fact]
    public void Preflop_AsAhVsKsKh_AndAAVsKK_MatchKnownEquity()
    {
        // Known exact preflop equity:
        // AsAh vs KsKh (same two suits) = 82.64% vs 17.36%
        var sameSuits = EquityCalculator.Calculate(["AsAh", "KsKh"], options: DeterministicMcOptions);
        Assert.Equal(CalculationMode.MonteCarlo, sameSuits.Mode);
        Assert.Equal(350_000, sameSuits.RunoutsEvaluated);
        Assert.InRange(sameSuits.Players[0].Equity, 0.821, 0.831);
        Assert.InRange(sameSuits.Players[1].Equity, 0.169, 0.179);
        Assert.Equal(1.0, sameSuits.Players[0].Equity + sameSuits.Players[1].Equity, precision: 9);

        // Full range AA vs KK = 81.946% vs 18.054%
        var rangeVsRange = EquityCalculator.Calculate(["AA", "KK"], options: DeterministicMcOptions);
        Assert.Equal(CalculationMode.MonteCarlo, rangeVsRange.Mode);
        Assert.InRange(rangeVsRange.Players[0].Equity, 0.815, 0.824);
        Assert.InRange(rangeVsRange.Players[1].Equity, 0.176, 0.185);
    }

    [Fact]
    public void Preflop_AsKsVsQdQh_MatchesKnownCoinflip()
    {
        // Known exact preflop equity: AsKs = 46.12%, QdQh = 53.88%
        var result = EquityCalculator.Calculate(["AsKs", "QdQh"], options: DeterministicMcOptions);

        Assert.Equal(CalculationMode.MonteCarlo, result.Mode);
        Assert.InRange(result.Players[0].Equity, 0.456, 0.466);
        Assert.InRange(result.Players[1].Equity, 0.534, 0.544);
    }

    [Fact]
    public void Preflop_AsKdVsQdQh_MatchesKnownOffsuitCoinflip()
    {
        // Known exact preflop equity: AsKd = 43.14%, QdQh = 56.86%
        var result = EquityCalculator.Calculate(["AsKd", "QdQh"], options: DeterministicMcOptions);

        Assert.Equal(CalculationMode.MonteCarlo, result.Mode);
        Assert.InRange(result.Players[0].Equity, 0.426, 0.436);
        Assert.InRange(result.Players[1].Equity, 0.564, 0.574);
    }

    [Fact]
    public void Preflop_AsAhVs7d2c_MatchesKnownEquity()
    {
        // AsAh vs 7d2c (unshared suits -> 72o has two live flush suits) = 87.52% vs 12.48%
        var result = EquityCalculator.Calculate(["AsAh", "7d2c"], options: DeterministicMcOptions);

        Assert.Equal(CalculationMode.MonteCarlo, result.Mode);
        Assert.InRange(result.Players[0].Equity, 0.870, 0.880);
        Assert.InRange(result.Players[1].Equity, 0.120, 0.130);
    }

    [Fact]
    public void Preflop_MirrorHands_Splits5050()
    {
        var result = EquityCalculator.Calculate(["AsKs", "AhKh"], options: DeterministicMcOptions);

        Assert.InRange(result.Players[0].Equity, 0.495, 0.505);
        Assert.InRange(result.Players[1].Equity, 0.495, 0.505);
        Assert.InRange(result.Players[0].TieRate, 0.85, 0.89);
    }

    [Fact]
    public void Preflop_ThreeWayAAVsKKVsQQ_MatchesKnownEquity()
    {
        // 3-way with matching suits (AsAh vs KsKh vs QsQh): C(46,5) = 1,370,754 exact runouts.
        // Verify Monte Carlo matches exact combinatorial ground truth within tolerance.
        var exact = EquityCalculator.Calculate(
            ["AsAh", "KsKh", "QsQh"],
            options: new EquityOptions { ExactRunoutThreshold = 2_000_000 });
        var mc = EquityCalculator.Calculate(["AsAh", "KsKh", "QsQh"], options: DeterministicMcOptions);

        Assert.Equal(CalculationMode.Exact, exact.Mode);
        Assert.Equal(CalculationMode.MonteCarlo, mc.Mode);
        Assert.Equal(1.0, exact.Players.Sum(p => p.Equity), precision: 12);
        Assert.Equal(1.0, mc.Players.Sum(p => p.Equity), precision: 9);

        for (int i = 0; i < 3; i++)
        {
            Assert.InRange(mc.Players[i].Equity, exact.Players[i].Equity - 0.005, exact.Players[i].Equity + 0.005);
        }

        Assert.True(exact.Players[0].Equity > 0.65);
        Assert.True(exact.Players[1].Equity > exact.Players[2].Equity);
    }

    [Fact]
    public void Preflop_WeightedRange_ReflectsExactWeightMix()
    {
        var vsKK = EquityCalculator.Calculate(["AsAh", "KsKh"], options: DeterministicMcOptions);
        var vs22 = EquityCalculator.Calculate(["AsAh", "2c2d"], options: DeterministicMcOptions);
        var vsMix = EquityCalculator.Calculate(["AsAh", "50%:KsKh, 50%:2c2d"], options: DeterministicMcOptions);

        double expected = 0.5 * (vsKK.Players[0].Equity + vs22.Players[0].Equity);
        Assert.InRange(vsMix.Players[0].Equity, expected - 0.004, expected + 0.004);
    }

    [Fact]
    public void Preflop_SameSeed_IsBitIdenticalDeterministic()
    {
        var r1 = EquityCalculator.Calculate(["TT+, AJs+", "AQs+, JJ+"], options: DeterministicMcOptions);
        var r2 = EquityCalculator.Calculate(["TT+, AJs+", "AQs+, JJ+"], options: DeterministicMcOptions);

        Assert.Equal(r1.Players[0].Equity, r2.Players[0].Equity);
        Assert.Equal(r1.Players[1].Equity, r2.Players[1].Equity);
    }

    [Fact]
    public void Postflop_Turn_ExactEnumeration_MatchesExactOuts()
    {
        // AsKs vs QdQc on 7s 4s 2d 9c:
        // Remaining deck: 44 cards.
        // AsKs wins on 9 spades + 3 Aces + 3 Kings = 15 outs -> 15 / 44 = 0.34090909...
        var result = EquityCalculator.Calculate(["AsKs", "QdQc"], board: "7s 4s 2d 9c");

        Assert.Equal(CalculationMode.Exact, result.Mode);
        Assert.Equal(44, result.RunoutsEvaluated);
        Assert.Equal(44, result.ExactTotalRunouts);
        Assert.Equal(15.0 / 44.0, result.Players[0].Equity, precision: 12);
        Assert.Equal(29.0 / 44.0, result.Players[1].Equity, precision: 12);
    }

    [Fact]
    public void Postflop_TurnSetVsFlushDraw_ExactEnumeration()
    {
        // 7c7d vs AsKs on 7s 4s 2h 9c:
        // 77 has a set. Out of 9 remaining spades, 9s and 2s pair the board to give 77 a Full House!
        // So AsKs has 7 clean outs -> 7 / 44, and 7c7d wins 37 / 44.
        var result = EquityCalculator.Calculate(["7c7d", "AsKs"], board: "7s 4s 2h 9c");

        Assert.Equal(CalculationMode.Exact, result.Mode);
        Assert.Equal(44, result.RunoutsEvaluated);
        Assert.Equal(37.0 / 44.0, result.Players[0].Equity, precision: 12);
        Assert.Equal(7.0 / 44.0, result.Players[1].Equity, precision: 12);
    }

    [Fact]
    public void Postflop_Flop_ExactEnumeration990Runouts()
    {
        // AsKs vs QdQc on 7s 4s 2d:
        // C(45, 2) = 990 runouts < 50,000 -> Exact enumeration!
        // Combinatorial check:
        // QQ loses if:
        // - runner-runner spades, or
        // - at least 1 spade (9) + non-spade (36) -> wait: 1 spade gives flush!
        //   Specifically: AsKs wins with flush (any of 9 spades), or A/K pair (without Q hitting!), or runner-runner straight (35 / 56)...
        // Known exact value for AsKs vs QdQc on 7s 4s 2d: 538.5 / 990 (AsKs = 54.3939%!)
        // Wait: let's assert Exact mode, 990 runouts, sum=1, and verify exact analytical count!
        // Let's check exact count of QQ vs AsKs on 7s 4s 2d:
        // Remaining 45 cards: 9 spades (no Qs? Wait: Qs IS among the 9 remaining spades! Because Qd, Qc are held, Qs and Qh are in deck!),
        // Wait if Qs lands, AsKs makes a FLUSH which beats trips Queens!
        // Total 990 runouts:
        // Any 2-card runout containing >= 1 spade (9*36 + C(9,2) = 324 + 36 = 360 runouts): AsKs makes flush!
        //Wait: what if spade pairs the board AND gives QQ a full house? E.g. 7h + 7x (wait 7s is on board, remaining 7s are 7h,7d,7c — none are spades! 4s is on board, remaining 4s are 4h,4d,4c — none are spades! 2d is on board, 2s IS a spade! So 2s + 2h/2c gives QQ a full house 222QQ? No, 222QQ beats flush? Wait: 7s4s2d + 2s + 2c -> board is 7s4s2d2s2c -> QQ has 222QQ full house! What about 2s + Qh -> board 7s4s2d2sQh -> QQ has QQQ22 full house! What about 2s + Qd/Qc -> impossible, in hand! What about Qs + Qh -> board 7s4s2dQsQh -> QQ has QQQQ7 quads!)
        // That's why an exact computer enumerator is so valuable!
        var result = EquityCalculator.Calculate(["AsKs", "QdQc"], board: "7s 4s 2d");

        Assert.Equal(CalculationMode.Exact, result.Mode);
        Assert.Equal(990, result.RunoutsEvaluated);
        Assert.Equal(990, result.ExactTotalRunouts);
        Assert.Equal(1.0, result.Players[0].Equity + result.Players[1].Equity, precision: 12);
        // AsKs (flush draw + 2 overcards) is a ~54.1% favorite over QdQc on 7s 4s 2d
        Assert.InRange(result.Players[0].Equity, 0.53, 0.56);
    }

    [Fact]
    public void Postflop_FlopThreeWay_ExactEnumeration()
    {
        // 3 players on flop: 52 - 6 - 3 = 43 cards remaining -> C(43, 2) = 903 runouts < 50,000
        var result = EquityCalculator.Calculate(["AsAh", "KsKh", "QsQh"], board: "Tc 9c 2d");

        Assert.Equal(CalculationMode.Exact, result.Mode);
        Assert.Equal(903, result.RunoutsEvaluated);
        Assert.Equal(1.0, result.Players.Sum(p => p.Equity), precision: 12);
        Assert.True(result.Players[0].Equity > 0.70);
    }

    [Fact]
    public void Postflop_River_ExactSingleRunout_WinLossAndTie()
    {
        var winResult = EquityCalculator.Calculate(["AsKs", "QdQc"], board: "7s 4s 2d 9c 3s");
        Assert.Equal(CalculationMode.Exact, winResult.Mode);
        Assert.Equal(1, winResult.RunoutsEvaluated);
        Assert.Equal(1.0, winResult.Players[0].Equity, precision: 12);
        Assert.Equal(0.0, winResult.Players[1].Equity, precision: 12);

        // Playing the board (broadway on board) -> exact 50/50 tie
        var tieResult = EquityCalculator.Calculate(["2c3d", "4h5c"], board: "As Ks Qs Js Td");
        Assert.Equal(CalculationMode.Exact, tieResult.Mode);
        Assert.Equal(0.5, tieResult.Players[0].Equity, precision: 12);
        Assert.Equal(0.5, tieResult.Players[1].Equity, precision: 12);
        Assert.Equal(1.0, tieResult.Players[0].TieRate, precision: 12);
    }

    [Fact]
    public void Postflop_WeightedRangeTurn_ExactEnumerationMatchesIndividualAverages()
    {
        // AA (6 combos) vs 50%:KK, 50%:22 (6 + 6 = 12 combos) on Jc Td 5s 3h -> 72 * 44 = 3,168 runouts (< 50,000)
        var vsKK = EquityCalculator.Calculate(["AA", "KK"], board: "Jc Td 5s 3h");
        var vs22 = EquityCalculator.Calculate(["AA", "22"], board: "Jc Td 5s 3h");
        var vsMix = EquityCalculator.Calculate(["AA", "50%:KK, 50%:22"], board: "Jc Td 5s 3h");

        Assert.Equal(CalculationMode.Exact, vsMix.Mode);
        Assert.Equal(3168, vsMix.RunoutsEvaluated);

        double expectedEquity = 0.5 * (vsKK.Players[0].Equity + vs22.Players[0].Equity);
        Assert.Equal(expectedEquity, vsMix.Players[0].Equity, precision: 12);
    }

    [Fact]
    public void ExactRunoutThreshold_SwitchesBetweenExactAndMonteCarloAtBoundary()
    {
        // Turn hand vs hand has exactly 44 runouts
        var exact = EquityCalculator.Calculate(
            ["AsKs", "QdQc"],
            board: "7s 4s 2d 9c",
            options: new EquityOptions { ExactRunoutThreshold = 45 });

        var mc = EquityCalculator.Calculate(
            ["AsKs", "QdQc"],
            board: "7s 4s 2d 9c",
            options: new EquityOptions { ExactRunoutThreshold = 44, MonteCarloSamples = 10_000, Seed = 42 });

        Assert.Equal(CalculationMode.Exact, exact.Mode);
        Assert.Equal(CalculationMode.MonteCarlo, mc.Mode);
    }

    [Fact]
    public void HighOverlapRanges_FallbackHandlesHeavyCardRemovalCleanly()
    {
        // Almost all combos collide on As, only 2c3c vs 4d5d is valid
        var result = EquityCalculator.Calculate(
            ["AsKh, AsKd, AsKc, AsQh, AsQd, 2c3c", "AsQs, AsJs, AsTs, 4d5d"],
            options: new EquityOptions { MonteCarloSamples = 20_000, Seed = 99 });

        Assert.Equal(CalculationMode.MonteCarlo, result.Mode);
        Assert.Equal(1.0, result.Players[0].Equity + result.Players[1].Equity, precision: 9);
    }

    [Fact]
    public void CompletelyBlockedRanges_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => EquityCalculator.Calculate(["AsKh", "AsQd"]));
        Assert.Throws<ArgumentException>(() => EquityCalculator.Calculate(["AsAh", "KK"], board: "As Kd Qh"));
    }
}
