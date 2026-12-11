using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Equity;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;
using Xunit;

namespace PokEV.Engine.Tests;

public class AdvancedFeaturesTests
{
    [Fact]
    public void HandMatrix_SelectPlusRange_PairsSuitedOffsuit_MatchesEquilabShortcuts()
    {
        // 66 is at row 8, col 8 -> 66+ (9 pairs = 54 combos)
        var pairsPlus = HandMatrix.SelectPlusRange(HandRange.Empty, 8, 8, 1.0);
        Assert.Equal(54, pairsPlus.Count);
        Assert.Equal(1.0, pairsPlus.GetWeight(Combo.Parse("6s6h")));
        Assert.Equal(1.0, pairsPlus.GetWeight(Combo.Parse("AsAh")));
        Assert.Equal(0.0, pairsPlus.GetWeight(Combo.Parse("5s5h")));

        // A5s is at row 0, col 9 -> A5s+ (A5s..AKs = 9 hands = 36 combos)
        var suitedPlus = HandMatrix.SelectPlusRange(HandRange.Empty, 0, 9, 0.5);
        Assert.Equal(36, suitedPlus.Count);
        Assert.Equal(18.0, suitedPlus.TotalWeight, precision: 6);
        Assert.Equal(0.5, suitedPlus.GetWeight(Combo.Parse("As5s")));
        Assert.Equal(0.5, suitedPlus.GetWeight(Combo.Parse("AsKs")));
        Assert.Equal(0.0, suitedPlus.GetWeight(Combo.Parse("As4s")));

        // K7o is at row 7, col 1 -> K7o+ (K7o..KQo = 6 hands = 72 combos)
        var offsuitPlus = HandMatrix.SelectPlusRange(HandRange.Empty, 7, 1, 1.0);
        Assert.Equal(72, offsuitPlus.Count);
        Assert.Equal(1.0, offsuitPlus.GetWeight(Combo.Parse("Ks7d")));
        Assert.Equal(1.0, offsuitPlus.GetWeight(Combo.Parse("KsQd")));
        Assert.Equal(0.0, offsuitPlus.GetWeight(Combo.Parse("Ks6d")));
        Assert.Equal(0.0, offsuitPlus.GetWeight(Combo.Parse("KsKd")));
    }

    [Fact]
    public void AutoRangeLibrary_AllDefaultProfilesParseCleanly_AndRoundTripJson()
    {
        var lib = AutoRangeLibrary.CreateDefault();
        Assert.NotEmpty(lib.Profiles);

        Assert.Equal([25, 50, 100], AutoRangeLibrary.GetStackDepths(GameFormat.CashGame));
        Assert.Equal([25, 50, 100], AutoRangeLibrary.GetStackDepths(GameFormat.Mtt));
        Assert.Equal([7, 14, 25], AutoRangeLibrary.GetStackDepths(GameFormat.Expresso));

        foreach (var profile in lib.Profiles)
        {
            var parsed = RangeParser.Parse(profile.Range);
            Assert.False(parsed.IsEmpty, $"Empty range for {profile}");
        }

        string tempPath = Path.Combine(Path.GetTempPath(), $"pokev_auto_{Guid.NewGuid():N}.json");
        try
        {
            lib.SaveToFile(tempPath);
            var reloaded = AutoRangeLibrary.LoadFromFile(tempPath);
            Assert.Equal(lib.Profiles.Count, reloaded.Profiles.Count);

            string btnOpen = reloaded.ResolveRangeText(GameFormat.Expresso, 14, AutoPlayerRole.Opener, "BTN", "Open Raise Standard");
            Assert.False(RangeParser.Parse(btnOpen).IsEmpty);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void PostflopAnalyzer_MadeHandsSumTo100Percent_AndClassifiesCorrectly()
    {
        // Board: Ah Kd 7s
        // AA: 3 combos (Set)
        // 77: 3 combos (Set)
        // AKs: 2 combos (AsKs, AcKc -> Two Pair)
        // QJs: 4 combos (High Card + Gutshot to Broadway)
        var range = RangeParser.Parse("AA, 77, AKs, QJs");
        var board = Card.ParseCards("Ah Kd 7s");

        var result = PostflopAnalyzer.Analyze(range, board);

        Assert.Equal(12, result.AvailableCombos);
        Assert.Equal(12.0, result.AvailableWeight, precision: 6);

        double totalMadePct = result.MadeHands.Sum(m => m.Percentage);
        Assert.Equal(100.0, totalMadePct, precision: 6);

        var sets = result.MadeHands.Single(m => m.Key == "set");
        Assert.Equal(6, sets.ComboCount); // 3 AA + 3 77
        Assert.Equal(50.0, sets.Percentage, precision: 6);

        var twoPair = result.MadeHands.Single(m => m.Key == "two_pair");
        Assert.Equal(2, twoPair.ComboCount);

        var gutshot = result.Draws.Single(d => d.Key == "gutshot");
        Assert.Equal(4, gutshot.ComboCount); // all 4 QJs combos have gutshot on A-K-7
    }

    [Fact]
    public void PostflopAnalyzer_DetectsFlushDrawAndOesdCorrectly()
    {
        // Board: 7h 6h 2c
        // JhTh -> Flush Draw (4 hearts)
        // 9s8s -> OESD (needs 5 or T)
        // 5h4h -> Flush Draw + OESD = Combo Draw!
        var range = RangeParser.Parse("JhTh, 9s8s, 5h4h");
        var board = Card.ParseCards("7h 6h 2c");

        var result = PostflopAnalyzer.Analyze(range, board);

        Assert.Equal(3, result.AvailableCombos);
        Assert.Equal(2, result.Draws.Single(d => d.Key == "flush_draw").ComboCount); // JhTh + 5h4h
        Assert.Equal(2, result.Draws.Single(d => d.Key == "oesd").ComboCount);       // 9s8s + 5h4h
        Assert.Equal(1, result.Draws.Single(d => d.Key == "combo_draw").ComboCount); // 5h4h
    }

    [Fact]
    public void PostflopAnalyzer_RangeDnaAndCardRemoval_SumTo100AndTrackBlockedCombos()
    {
        // Range: AA (6 combos), KdQd (1 combo -> blocked by Kd on board!), JhTh (1 combo -> pure draw on 7h6h? no on AhKd7s? let's use Ah Kd 7s)
        // Board: Ah Kd 7s
        // AA -> 3 combos blocked (AsAh, AhAd, AhAc), 3 left (Strong: Set)
        // KQs -> 1 combo blocked (KhQh no, wait Ah is on board, Kd is on board -> KdQd blocked, 3 left: KsQs, KhQh, KcQc = Medium: Top Pair K? No, Top Pair is Ace, Kd is 2nd board rank -> Mid Pair)
        // QsJs -> 1 combo (Pure draw: Gutshot to T)
        // 3c2c -> 1 combo (Air)
        var range = RangeParser.Parse("AA, KQs, QsJs, 3c2c");
        var board = Card.ParseCards("Ah Kd 7s");
        var result = PostflopAnalyzer.Analyze(range, board);

        Assert.Equal(12, result.OriginalCombos); // 6 AA + 4 KQs + 1 QsJs + 1 3c2c
        Assert.Equal(8, result.AvailableCombos); // 3 AA + 3 KQs + 1 QsJs + 1 3c2c
        Assert.Equal(4, result.BlockedCombos);

        double dnaTotal = result.RangeDna.StrongHandsPct
                        + result.RangeDna.MediumHandsPct
                        + result.RangeDna.PureDrawsPct
                        + result.RangeDna.AirPct;
        Assert.Equal(100.0, dnaTotal, precision: 6);
        Assert.Equal(3.0 / 8.0 * 100.0, result.RangeDna.StrongHandsPct, precision: 6);
        Assert.Equal(3.0 / 8.0 * 100.0, result.RangeDna.MediumHandsPct, precision: 6);
        Assert.Equal(1.0 / 8.0 * 100.0, result.RangeDna.PureDrawsPct, precision: 6);
        Assert.Equal(1.0 / 8.0 * 100.0, result.RangeDna.AirPct, precision: 6);
    }

    [Fact]
    public void PresetBoardsAndBoardGenerator_ProduceValidNonOverlappingBoards()
    {
        Assert.NotEmpty(PresetBoards.All);
        foreach (var preset in PresetBoards.All)
        {
            var cards = Card.ParseCards(preset.BoardText);
            Assert.Equal(3, cards.Length);
        }

        var rng = new Random(42);
        var dead = Card.ParseCards("As Ks");

        // 0 -> 3 (Flop)
        var flop = BoardGenerator.DrawRandomStep([], dead, rng);
        Assert.Equal(3, flop.Length);
        Assert.False(CardMask.FromCards(flop).Overlaps(CardMask.FromCards(dead)));

        // 3 -> 4 (Turn)
        var turn = BoardGenerator.DrawRandomStep(flop, dead, rng);
        Assert.Equal(4, turn.Length);
        Assert.Equal(flop, turn[..3]);

        // 4 -> 5 (River)
        var river = BoardGenerator.DrawRandomStep(turn, dead, rng);
        Assert.Equal(5, river.Length);
        Assert.Equal(turn, river[..4]);
        Assert.Equal(5, CardMask.FromCards(river).Count);

        // 5 -> 3 (Fresh Flop)
        var nextFlop = BoardGenerator.DrawRandomStep(river, dead, rng);
        Assert.Equal(3, nextFlop.Length);
    }

    [Fact]
    public void PreflopHandRanking_CoversAll169Hands_AndSliderStepsMonotonicallyDownToAA()
    {
        Assert.Equal(169, PreflopHandRanking.Ordered169.Count);
        Assert.Equal(169, PreflopHandRanking.Ordered169.Distinct().Count());
        Assert.Equal(1326, PreflopHandRanking.GetTopPercentageRange(100.0).Count);
        Assert.Equal(0, PreflopHandRanking.GetTopPercentageRange(0.0).Count);

        // Small >0% keeps AA only
        var aaOnly = PreflopHandRanking.GetTopPercentageRange(0.5);
        Assert.Equal(6, aaOnly.Count);
        Assert.Equal(1.0, aaOnly.GetWeight(Combo.Parse("AsAh")));

        // Monotonic growth from 1% -> 10% -> 30% -> 70% -> 100%
        int prevCount = 0;
        foreach (double pct in new[] { 0.5, 5.0, 15.0, 40.0, 75.0, 100.0 })
        {
            var r = PreflopHandRanking.GetTopPercentageRange(pct);
            Assert.True(r.Count >= prevCount);
            prevCount = r.Count;
        }

        // Equilab 55.8% calibration (740 combos): 33+ without 22, A2o+/K4o+/Q6o+/J7o+/T7o+/97o+/87o, J3s+/T5s+/95s+/85s+/75s+/65s
        var top558 = PreflopHandRanking.GetTopPercentageRange(55.8);
        Assert.Equal(740, top558.Count);
        Assert.True(top558.Contains(Combo.Parse("3s3h")));
        Assert.False(top558.Contains(Combo.Parse("2s2h")));
        Assert.True(top558.Contains(Combo.Parse("Ks4h")));
        Assert.True(top558.Contains(Combo.Parse("Qs6h")));
        Assert.True(top558.Contains(Combo.Parse("Js7h")));
        Assert.True(top558.Contains(Combo.Parse("Ts7h")));
        Assert.True(top558.Contains(Combo.Parse("8s7h")));
        Assert.True(top558.Contains(Combo.Parse("Js3s")));
        Assert.False(top558.Contains(Combo.Parse("5s4s")));
        Assert.False(top558.Contains(Combo.Parse("7s6h")));

        // Equilab 75.87% calibration (1006 combos): 85o & 52s & 43s in; 82s & J3o out
        var top7587 = PreflopHandRanking.GetTopPercentageRange(75.87);
        Assert.Equal(1006, top7587.Count);
        Assert.True(top7587.Contains(Combo.Parse("8s5h")));
        Assert.True(top7587.Contains(Combo.Parse("5s2s")));
        Assert.True(top7587.Contains(Combo.Parse("4s3s")));
        Assert.False(top7587.Contains(Combo.Parse("8s2s")));
        Assert.False(top7587.Contains(Combo.Parse("Js3h")));

        // Equilab 88.24% calibration (1170 combos): T2o & 94o & 54o in; 53o out
        var top8824 = PreflopHandRanking.GetTopPercentageRange(88.24);
        Assert.Equal(1170, top8824.Count);
        Assert.True(top8824.Contains(Combo.Parse("Ts2h")));
        Assert.True(top8824.Contains(Combo.Parse("9s4h")));
        Assert.True(top8824.Contains(Combo.Parse("5s4h")));
        Assert.False(top8824.Contains(Combo.Parse("5s3h")));
    }

    [Fact]
    public void PreflopStatsAnalyzer_ExactHand_ComputesExact19600FlopsWithBlockersAndProjections()
    {
        // Exact hand AsKh: 2 cards removed -> C(50, 3) = 19,600 exact flops!
        // Mathematical check for pairing A or K on flop (3 Aces + 3 Kings = 6 outs in 50 cards):
        // P(pair A or K on flop) = 1 - C(44, 3) / C(50, 3) = 1 - 13244 / 19600 = 32.42857%
        // Plus pocket pairs on board (3 cards of same other rank or 2 cards of same rank -> board pair gives OnePair!).
        var ak = RangeParser.Parse("AsKh");
        var stats = PreflopStatsAnalyzer.Analyze(ak, riverProjectionSamples: 40_000, seed: 12345UL);

        Assert.Equal(1, stats.AvailableCombos);
        Assert.True(stats.IsExactFlop);
        Assert.InRange(stats.AverageShowdownEquityVsRandomPct, 63.0, 68.0);
        Assert.True(stats.GlobalFlopHitPct > 30.0);

        // AA exact hand vs random: ~85.2% showdown equity, >99% pair+ at river
        var aa = RangeParser.Parse("AsAh");
        var aaStats = PreflopStatsAnalyzer.Analyze(aa, riverProjectionSamples: 40_000, seed: 12345UL);
        Assert.True(aaStats.IsExactFlop);
        Assert.InRange(aaStats.AverageShowdownEquityVsRandomPct, 83.5, 87.0);
        Assert.Equal(100.0, aaStats.FlopFrequencies.Single(f => f.Key == "any_pair").Percentage, precision: 6);
    }

    [Fact]
    public void EquityCalculator_MainVsRange_AppliesStrictCardRemovalBlockers()
    {
        // AsAh vs AA: AsAh blocks 3 of the 6 AA combos, leaving only 3 valid opponent combos (AdAc, AdAh? no Ah blocked -> only 1 combo: AdAc!)
        // On a Turn board 7c 4d 2s 9h -> 1 matchup (AsAh vs AdAc) * 44 runouts = 44 exact runouts!
        var result = EquityCalculator.Calculate(["AsAh", "AA"], board: "7c 4d 2s 9h");

        Assert.Equal(CalculationMode.Exact, result.Mode);
        Assert.Equal(44, result.RunoutsEvaluated);
        Assert.Equal(1, result.Players[0].AvailableCombos);
        Assert.Equal(6, result.Players[1].AvailableCombos); // Before mutual hand removal
        Assert.Equal(0.5, result.Players[0].Equity, precision: 12);
        Assert.Equal(0.5, result.Players[1].Equity, precision: 12);
    }

    [Fact]
    public void PercentageFormatter_Formats4SignificantDigits_AndClampsTo0And100()
    {
        Assert.Equal("81.92 %", PercentageFormatter.Format(81.923));
        Assert.Equal("12.45 %", PercentageFormatter.Format(12.45));
        Assert.Equal("4.321 %", PercentageFormatter.Format(4.3214));
        Assert.Equal("0.4521 %", PercentageFormatter.Format(0.45213));
        Assert.Equal("100.0 %", PercentageFormatter.Format(100.0));
        Assert.Equal("100.0 %", PercentageFormatter.Format(103.5));
        Assert.Equal("0.000 %", PercentageFormatter.Format(-2.5));
        Assert.Equal("0.000 %", PercentageFormatter.Format(double.NaN));
    }

    [Fact]
    public void BoardTextureAnalyzer_AllPresets_SumTo100AndRemainBounded()
    {
        var range = RangeParser.Parse("TT+, AJs+, KQo, 50%:A5s");

        foreach (var preset in PresetBoards.All)
        {
            var sample = Card.ParseCards(preset.BoardText);
            Assert.True(PresetBoards.MatchesFlop(preset.Id, sample[0], sample[1], sample[2]),
                $"Sample board '{preset.BoardText}' should match texture '{preset.Id}'.");

            var result = BoardTextureAnalyzer.Analyze(range, preset);
            Assert.True(result.ValidFlopsEvaluated > 0);
            Assert.Equal(100.0, result.MadeHands.Sum(m => m.Percentage), precision: 6);

            double dnaSum = result.RangeDna.StrongHandsPct
                          + result.RangeDna.MediumHandsPct
                          + result.RangeDna.PureDrawsPct
                          + result.RangeDna.AirPct;
            Assert.Equal(100.0, dnaSum, precision: 6);

            foreach (var m in result.MadeHands)
            {
                Assert.InRange(m.Percentage, 0.0, 100.0);
            }

            foreach (var d in result.Draws)
            {
                Assert.InRange(d.Percentage, 0.0, 100.0);
            }
        }
    }

    [Fact]
    public void BoardGenerator_PerStreetAndPresetDraws_WorkCleanly()
    {
        var rng = new Random(123);
        var dead = Card.ParseCards("As Ks");

        var flop = BoardGenerator.DrawRandomFlop(dead, rng);
        Assert.Equal(3, flop.Length);
        Assert.False(CardMask.FromCards(flop).Overlaps(CardMask.FromCards(dead)));

        var turn = BoardGenerator.DrawRandomTurn(flop, dead, rng);
        Assert.Equal(4, turn.Length);
        Assert.Equal(flop, turn[..3]);

        var river = BoardGenerator.DrawRandomRiver(turn, dead, rng);
        Assert.Equal(5, river.Length);
        Assert.Equal(turn, river[..4]);

        var full = BoardGenerator.DrawFullBoard([], dead, rng);
        Assert.Equal(5, full.Length);
        Assert.False(CardMask.FromCards(full).Overlaps(CardMask.FromCards(dead)));

        foreach (var preset in PresetBoards.All)
        {
            var drawn = BoardGenerator.DrawRandomFlopForPreset(preset.Id, dead, rng);
            Assert.Equal(3, drawn.Length);
            Assert.False(CardMask.FromCards(drawn).Overlaps(CardMask.FromCards(dead)));
            Assert.True(PresetBoards.MatchesFlop(preset.Id, drawn[0], drawn[1], drawn[2]));
        }
    }

    [Fact]
    public void PreflopHandRanking_GetPercentageIntervalRange_PartitionsCleanly()
    {
        var top5 = PreflopHandRanking.GetTopPercentageRange(5.0);
        var top20 = PreflopHandRanking.GetTopPercentageRange(20.0);
        var band0To20 = PreflopHandRanking.GetPercentageIntervalRange(0.0, 20.0);
        var band5To20 = PreflopHandRanking.GetPercentageIntervalRange(5.0, 20.0);

        Assert.Equal(top20.Count, band0To20.Count);
        Assert.Equal(top20.Count - top5.Count, band5To20.Count);
        Assert.False(band5To20.Contains(Combo.Parse("AsAh"))); // AA excluded above 5%
        Assert.True(PreflopHandRanking.GetPercentageIntervalRange(25.0, 20.0).IsEmpty);
    }

    [Fact]
    public void HandMatrix_IntervalCopyAndQuickAdd_ProduceExpectedCombosAndWeights()
    {
        // Vertical offsuit interval: AJo (3,0) -> A9o (5,0) = AJo, ATo, A9o (3 * 12 = 36 combos)
        var vertical = HandMatrix.GetIntervalCells(3, 0, 5, 0);
        Assert.Equal([(3, 0), (4, 0), (5, 0)], vertical);
        var weighted = HandMatrix.SetCellsWeight(HandRange.Empty, vertical, 0.5);
        Assert.Equal(36, weighted.Count);
        Assert.Equal(18.0, weighted.TotalWeight, precision: 6);
        Assert.Equal(0.5, weighted.GetWeight(Combo.Parse("AsTd")));

        // Horizontal suited interval: AJs (0,3) -> A9s (0,5)
        Assert.Equal([(0, 3), (0, 4), (0, 5)], HandMatrix.GetIntervalCells(0, 3, 0, 5));

        // Diagonal pair interval: JJ (3,3) -> 88 (6,6)
        Assert.Equal([(3, 3), (4, 4), (5, 5), (6, 6)], HandMatrix.GetIntervalCells(3, 3, 6, 6));

        // Quick-add buttons: Broadway (5 pairs*6 + 10 suited*4 + 10 offsuit*12 = 190) and Suited (78*4 = 312)
        var broadway = HandMatrix.AddBroadway(HandRange.Empty);
        Assert.Equal(190, broadway.Count);
        Assert.True(broadway.Contains(Combo.Parse("TsTd")));
        Assert.True(broadway.Contains(Combo.Parse("KsQd")));
        Assert.False(broadway.Contains(Combo.Parse("9s9d")));

        var suited = HandMatrix.AddSuited(HandRange.Empty);
        Assert.Equal(78 * 4, suited.Count); // 78 suited hand classes * 4 combos = 312
    }

    [Fact]
    public void PreflopStatsAnalyzer_EmptyBoard_ComputesFullFlopMadeHandsAndDraws()
    {
        var top20 = PreflopHandRanking.GetPercentageIntervalRange(0.0, 20.0);
        var stats = PreflopStatsAnalyzer.Analyze(top20, riverProjectionSamples: 20_000, seed: 777UL);

        Assert.Equal(13, stats.FlopMadeHands.Count);
        Assert.Equal(6, stats.FlopDraws.Count);
        Assert.Equal(9, stats.RiverProjections.Count);
        Assert.Equal(100.0, stats.FlopMadeHands.Sum(m => m.Percentage), precision: 6);

        foreach (var item in stats.FlopMadeHands.Concat(stats.FlopDraws))
        {
            Assert.InRange(item.Percentage, 0.0, 100.0);
        }

        foreach (var r in stats.RiverProjections)
        {
            Assert.InRange(r.Percentage, 0.0, 100.0);
        }
    }

    [Fact]
    public void PostflopAnalyzer_AnalyzeRiverProjections_FlopTurnRiver_AreBoundedAndAccurate()
    {
        var hand = RangeParser.Parse("AsKs");

        // River (5 cards): AsKs already made Flush -> Flush+ = 100%
        var river = PostflopAnalyzer.AnalyzeRiverProjections(hand, Card.ParseCards("7s 4s 2d 9c 3s"));
        Assert.Equal(100.0, river.Single(r => r.Key == "river_flush").Percentage, precision: 6);
        Assert.Equal(0.0, river.Single(r => r.Key == "river_full_plus").Percentage, precision: 6);

        // Turn (4 cards): 9 remaining spades + 3 Aces + 3 Kings = 15 outs out of 46 remaining cards (As, Ks, 7s, 4s, 2d, 9c used = 46 left)
        var turn = PostflopAnalyzer.AnalyzeRiverProjections(hand, Card.ParseCards("7s 4s 2d 9c"));
        Assert.Equal(9.0 / 46.0 * 100.0, turn.Single(r => r.Key == "river_flush").Percentage, precision: 4);

        // Flop (3 cards): monotonic probabilities from OnePair+ down to StraightFlush
        var range = PreflopHandRanking.GetPercentageIntervalRange(0, 20);
        var flop = PostflopAnalyzer.AnalyzeRiverProjections(range, Card.ParseCards("As Kd 7c"), seed: 42UL);
        Assert.Equal(9, flop.Count);
        foreach (var item in flop)
        {
            Assert.InRange(item.Percentage, 0.0, 100.0);
        }
    }

    [Fact]
    public void PostflopAnalyzer_ApplyCategoryAndComboFilter_SupportsReverseAndPreciseExceptions()
    {
        // Board: Ah Kd 7s
        // AA (3 left -> set), KQs (3 left -> mid_pair), KsQs/KhQh/KcQc, KhJh (1 combo -> high_card / K high), 3c2c (1 combo -> high_card)
        var range = RangeParser.Parse("AA, KQs, KhJh, 3c2c");
        var board = Card.ParseCards("Ah Kd 7s");
        var analysis = PostflopAnalyzer.Analyze(range, board);
        var filtered = range.ApplyCardRemoval(CardMask.FromCards(board));
        var allCats = analysis.MadeHands.Concat(analysis.Draws).ToList();

        // Normal mode: select "set" only -> 3 AA combos
        var setsOnly = PostflopAnalyzer.ApplyCategoryAndComboFilter(filtered, allCats, ["set"], isReverseMode: false);
        Assert.Equal(3, setsOnly.Count);

        // Reverse mode: exclude "high_card" (folds KhJh and 3c2c), EXCEPT include KhJh explicitly!
        var exceptionIds = new HashSet<short> { Combo.Parse("KhJh").Id };
        var reversedWithException = PostflopAnalyzer.ApplyCategoryAndComboFilter(
            filtered, allCats, ["high_card"], isReverseMode: true, includedComboIds: exceptionIds);

        Assert.Equal(7, reversedWithException.Count); // 3 AA + 3 KQs + KhJh (excludes 3c2c)
        Assert.True(reversedWithException.Contains(Combo.Parse("KhJh")));
        Assert.False(reversedWithException.Contains(Combo.Parse("3c2c")));
    }

    [Fact]
    public void PreflopStatsAnalyzer_EmptyBoard_ComputesValidRangeDnaSummingTo100()
    {
        var range = RangeParser.Parse("AA, KK, AKs, 76s, 32o");
        var stats = PreflopStatsAnalyzer.Analyze(range, riverProjectionSamples: 150, seed: 7UL);

        double sum = stats.RangeDna.StrongHandsPct + stats.RangeDna.MediumHandsPct + stats.RangeDna.PureDrawsPct + stats.RangeDna.AirPct;
        Assert.Equal(100.0, sum, precision: 5);
        Assert.InRange(stats.RangeDna.StrongHandsPct, 0.0, 100.0);
        Assert.InRange(stats.RangeDna.MediumHandsPct, 0.0, 100.0);
        Assert.InRange(stats.RangeDna.PureDrawsPct, 0.0, 100.0);
        Assert.InRange(stats.RangeDna.AirPct, 0.0, 100.0);
    }

    [Fact]
    public void StreetFilterEvaluator_MultiColorPartitionReverseAndContinuity_WorkCorrectly()
    {
        // Range: AA, KQs, 3c2c on Flop Ah Kd 7s -> Turn 2s -> River 9h
        var range = RangeParser.Parse("AA, KQs, 3c2c");
        var flop = Card.ParseCards("Ah Kd 7s");
        var flopInput = range.ApplyCardRemoval(CardMask.FromCards(flop));
        var flopAnalysis = PostflopAnalyzer.Analyze(flopInput, flop);
        var flopCats = flopAnalysis.MadeHands.Concat(flopAnalysis.Draws).ToList();

        // Filter 0 ("Call"): AA (set) -> 3 combos
        // Filter 1 ("Bluff", Reversed): initially selects high_card (3c2c, 1 combo) -> wait: if we exclude high_card by selecting set+mid_pair then reverse, OR select AA + 3c2c in filter 1? Let's test normal Filter 0 ("set") + Reversed Filter 1 (selects "high_card" so reversed keeps AA+KQs, which overlaps AA but Filter 0 takes priority) -> better: test Filter 0 (normal "set") + Filter 1 ("mid_pair") leaving 3c2c unassigned
        var f0 = new ColorFilterDefinition(0, "Raise", new HashSet<string> { "set" }, new HashSet<short>(), new HashSet<short>(), IsReversed: false);
        var f1 = new ColorFilterDefinition(1, "Call", new HashSet<string> { "mid_pair" }, new HashSet<short>(), new HashSet<short>(), IsReversed: false);
        var f2 = new ColorFilterDefinition(2, "Empty", new HashSet<string>(), new HashSet<short>(), new HashSet<short>(), IsReversed: false);

        var flopResult = StreetFilterEvaluator.Evaluate(flopInput, flopCats, [f0, f1, f2]);
        Assert.True(flopResult.HasActiveFilters);
        Assert.Equal(6, flopResult.RetainedUnionRange.Count); // 3 AA + 3 KQs; 3c2c is dropped!
        Assert.False(flopResult.RetainedUnionRange.Contains(Combo.Parse("3c2c")));

        double totalPct = flopResult.Filters.Sum(f => f.AssignedPercentage) + flopResult.UnassignedPercentage;
        Assert.Equal(100.0, totalPct, precision: 6);

        // Turn 2s: feed RetainedUnionRange (after card removal of 2s). 3c2c cannot reappear even if Turn brings a 2!
        var turnBoard = Card.ParseCards("Ah Kd 7s 2s");
        var turnInput = flopResult.RetainedUnionRange.ApplyCardRemoval(Card.Parse("2s").Mask);
        Assert.False(turnInput.Contains(Combo.Parse("3c2c")));

        var turnAnalysis = PostflopAnalyzer.Analyze(turnInput, turnBoard);
        var turnCats = turnAnalysis.MadeHands.Concat(turnAnalysis.Draws).ToList();

        // On Turn, test Reverse on Filter 0: select "set" (AA) as what we DON'T want, enable Reverse -> keeps all non-sets (KQs)
        var turnF0 = new ColorFilterDefinition(0, "Non-Set", new HashSet<string> { "set" }, new HashSet<short>(), new HashSet<short>(), IsReversed: true);
        var turnResult = StreetFilterEvaluator.Evaluate(turnInput, turnCats, [turnF0]);
        Assert.Equal(3, turnResult.RetainedUnionRange.Count); // only KQs kept
        Assert.False(turnResult.RetainedUnionRange.Contains(Combo.Parse("AcAs")));
        Assert.Equal(100.0, turnResult.Filters[0].AssignedPercentage + turnResult.UnassignedPercentage, precision: 6);
    }

    [Fact]
    public void HandMatrix_AddPocketPairs_SelectsAll13Pairs()
    {
        var pairs = HandMatrix.AddPocketPairs(HandRange.Empty);
        Assert.Equal(13 * 6, pairs.Count);
        Assert.True(pairs.Contains(Combo.Parse("AsAh")));
        Assert.True(pairs.Contains(Combo.Parse("2c2d")));
        Assert.False(pairs.Contains(Combo.Parse("AsKs")));
    }

    [Fact]
    public void HandMatrix_GetCellCombosAndSetCombosWeight_HandlesPartialSuitSelectionCleanly()
    {
        // Pairs (0,0 = AA): 6 combos
        var aaCombos = HandMatrix.GetCellCombos(0, 0);
        Assert.Equal(6, aaCombos.Count);

        // Suited (0,1 = AKs): 4 combos
        var aksCombos = HandMatrix.GetCellCombos(0, 1);
        Assert.Equal(4, aksCombos.Count);

        // Offsuit (3,1 = KJo -> row=3(J), col=1(K)): 12 combos, first 3 carry Ks
        var kjoCombos = HandMatrix.GetCellCombos(3, 1);
        Assert.Equal(12, kjoCombos.Count);
        var ksKjo = kjoCombos.Where(c => c.Card1.Rank == Rank.King && c.Card1.Suit == Suit.Spades).ToList();
        Assert.Equal(3, ksKjo.Count);

        // Selecting only KsJh, KsJd, KsJc formats as partial explicit combos (3/12)
        var partial = HandMatrix.SetCombosWeight(HandRange.Empty, ksKjo, 1.0);
        Assert.Equal(3, partial.Count);
        var cell = HandMatrix.FromRange(partial)[3, 1];
        Assert.Equal("KJo", cell.Label);
        Assert.Equal(3, cell.ActiveCombos);
        Assert.Equal(12, cell.MaxCombos);
        Assert.False(cell.IsUniform);

        string formatted = HandMatrix.FormatCompact(partial);
        var reparsed = RangeParser.Parse(formatted);
        Assert.Equal(3, reparsed.Count);
        Assert.True(reparsed.Contains(Combo.Parse("KsJh")));
        Assert.True(reparsed.Contains(Combo.Parse("KsJd")));
        Assert.True(reparsed.Contains(Combo.Parse("KsJc")));
    }

    [Fact]
    public void AutoRangeLibrary_ResolveStandardPositionRangeText_ReturnsValidRangesForAllPositionsAndFormats()
    {
        var library = AutoRangeLibrary.CreateDefault();

        foreach (GameFormat fmt in Enum.GetValues<GameFormat>())
        {
            var positions = AutoRangeLibrary.GetStandardPositions(fmt);
            Assert.Contains("BTN", positions);
            Assert.Contains("BB", positions);

            foreach (int stack in AutoRangeLibrary.GetStackDepths(fmt))
            {
                foreach (var pos in positions)
                {
                    string rangeText = library.ResolveStandardPositionRangeText(fmt, stack, pos);
                    var parsed = RangeParser.Parse(rangeText);
                    Assert.False(parsed.IsEmpty, $"Standard position range {fmt} {stack}bb {pos} should not be empty.");
                }
            }
        }
    }

    [Fact]
    public void EquityCalculator_SupportsCancellationAndOneMillionThreshold()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            EquityCalculator.Calculate(
                ["AA,KK", "QQ,JJ"],
                options: new EquityOptions { ExactRunoutThreshold = 1_000_000, MonteCarloSamples = 1_000_000 },
                cancellationToken: cts.Token));

        // Exact enumeration below 1,000,000 runouts (e.g. flop As Kd 7s -> ~990 * matchups)
        var exact = EquityCalculator.Calculate(
            ["AhAd", "KcQs"],
            board: "2c 7d 9s",
            options: new EquityOptions { ExactRunoutThreshold = 1_000_000, MonteCarloSamples = 1_000_000 });
        Assert.Equal(CalculationMode.Exact, exact.Mode);
        Assert.Equal(1.0, exact.Players.Sum(p => p.Equity), precision: 8);
    }

    [Fact]
    public void TrainingQuizService_ScoringPower15_BothModesAndHistoryRepository_WorkAccurately()
    {
        // Scoring rule: points = |real - guessed|^1.5 (0 is best)
        var exact = TrainingQuizService.ComputeScore(35.0, 35.0);
        Assert.Equal(0.0, exact.AbsoluteErrorPercent, precision: 6);
        Assert.Equal(0.0, exact.PointsAdded, precision: 6);

        var err4 = TrainingQuizService.ComputeScore(40.0, 36.0); // 4^1.5 = 8.0
        Assert.Equal(4.0, err4.AbsoluteErrorPercent, precision: 6);
        Assert.Equal(8.0, err4.PointsAdded, precision: 6);

        var library = AutoRangeLibrary.CreateDefault();
        var service = new TrainingQuizService(library, seed: 42);

        // Mode 1 Preflop (board empty, no Call/Fold or pot odds)
        var preflopQ = service.GenerateQuestion(TrainingMode.Equity, EquityQuestionScope.PreflopOnly);
        Assert.Equal(TrainingMode.Equity, preflopQ.Mode);
        Assert.True(preflopQ.IsPreflopSpot);
        Assert.Empty(preflopQ.FlopCards);
        Assert.False(preflopQ.HeroRange.IsEmpty);
        Assert.False(preflopQ.VillainRange.IsEmpty);
        Assert.InRange(preflopQ.ActualPercent, 0.0, 100.0);

        // Mode 1 Flop (3-card board)
        var flopQ = service.GenerateQuestion(TrainingMode.Equity, EquityQuestionScope.FlopOnly);
        Assert.Equal(TrainingMode.Equity, flopQ.Mode);
        Assert.False(flopQ.IsPreflopSpot);
        Assert.Equal(3, flopQ.FlopCards.Length);
        Assert.InRange(flopQ.ActualPercent, 0.0, 100.0);

        // Mode 2 Range Hit Rate
        var hitQ = service.GenerateQuestion(TrainingMode.RangeHitRate);
        Assert.Equal(TrainingMode.RangeHitRate, hitQ.Mode);
        Assert.Equal(3, hitQ.FlopCards.Length);
        Assert.Null(hitQ.HeroHand);
        Assert.False(hitQ.HeroRange.IsEmpty);
        Assert.InRange(hitQ.ActualPercent, 0.0, 100.0);

        // Performance JSON history persistence + period filtering
        string tempPath = Path.Combine(Path.GetTempPath(), $"pokev_training_test_{Guid.NewGuid():N}.json");
        try
        {
            var repo = new JsonTrainingHistoryRepository(tempPath);
            var now = DateTimeOffset.UtcNow;
            repo.Append(new TrainingSessionRecord("s1", TrainingMode.Equity, now.AddMonths(-18), 42.5, 4.1, 10));
            repo.Append(new TrainingSessionRecord("s2", TrainingMode.Equity, now.AddMonths(-4), 21.0, 2.5, 10));
            repo.Append(new TrainingSessionRecord("s3", TrainingMode.RangeHitRate, now.AddDays(-5), 14.2, 1.9, 10));

            var all = repo.LoadAll();
            Assert.Equal(3, all.Count);
            Assert.Single(JsonTrainingHistoryRepository.FilterByPeriod(all, TrainingPeriod.OneMonth, now));
            Assert.Equal(2, JsonTrainingHistoryRepository.FilterByPeriod(all, TrainingPeriod.OneYear, now).Count);
            Assert.Equal(3, JsonTrainingHistoryRepository.FilterByPeriod(all, TrainingPeriod.All, now).Count);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void EvCalculator_ComputesFoldCallBetEvAndEqr_Accurately()
    {
        // Pot = 10 bb, Stack = 100 bb, Bet = 5 bb (50% pot -> req Call = 25%)
        // 40% combos retained => %Fold = 60%, %Call = 40%, RawEq = 30%, EQR = 100%
        var res = EvCalculator.Compute(potBb: 10.0, effectiveStackBb: 100.0, betBb: 5.0, retainedCombosPercent: 40.0, rawEquityPercent: 30.0, eqrPercent: 100.0);
        Assert.Equal(60.0, res.FoldPercent, precision: 6);
        Assert.Equal(40.0, res.CallPercent, precision: 6);
        Assert.Equal(25.0, res.RequiredCallEquityPercent, precision: 6);
        Assert.True(res.IsCallProfitable); // 30% >= 25%
        Assert.Equal(1.0, res.CallEvBb, precision: 6); // 0.3*(15) - 0.7*(5) = +1.0 bb
        Assert.Equal(6.4, res.BetEvBb, precision: 6);  // 0.6*10 + 0.4*1.0 = +6.4 bb

        // Lower EQR to 80% OOP => RealizedEq = 24% < 25% => Call becomes unprofitable
        var oop = EvCalculator.Compute(potBb: 10.0, effectiveStackBb: 100.0, betBb: 5.0, retainedCombosPercent: 40.0, rawEquityPercent: 30.0, eqrPercent: 80.0);
        Assert.Equal(24.0, oop.RealizedEquityPercent, precision: 6);
        Assert.False(oop.IsCallProfitable);
        Assert.Equal(-0.2, oop.CallEvBb, precision: 6);
        Assert.Equal(5.92, oop.BetEvBb, precision: 6);
    }

    [Fact]
    public void HandStrengthClassifier_AutoNamesFiltersAccuratelyIntoSixBuckets()
    {
        var board = Card.ParseCards("As 9d 4c");
        var range = RangeParser.Parse("AA, A9s, AQs, KQo, JTs, 7s6s, KJo");
        var avail = range.ApplyCardRemoval(CardMask.FromCards(board));
        var post = PostflopAnalyzer.Analyze(avail, board);
        var cats = post.MadeHands.Concat(post.Draws).ToList();

        Assert.Equal("Nuts", HandStrengthClassifier.GetBucketLabel(
            HandStrengthClassifier.InferDominantBucket(HandRange.Empty, cats, new HashSet<string> { "straight", "flush" }, board)));
        Assert.Equal("Main forte", HandStrengthClassifier.GetBucketLabel(
            HandStrengthClassifier.InferDominantBucket(HandRange.Empty, cats, new HashSet<string> { "trips" }, board)));
        Assert.Equal("Main moyenne", HandStrengthClassifier.GetBucketLabel(
            HandStrengthClassifier.InferDominantBucket(HandRange.Empty, cats, new HashSet<string> { "top_pair", "overpair" }, board)));
        Assert.Equal("Bluff catch / SDV", HandStrengthClassifier.GetBucketLabel(
            HandStrengthClassifier.InferDominantBucket(HandRange.Empty, cats, new HashSet<string> { "underpair" }, board)));
        Assert.Equal("Draw", HandStrengthClassifier.GetBucketLabel(
            HandStrengthClassifier.InferDominantBucket(HandRange.Empty, cats, new HashSet<string> { "flush_draw", "oesd" }, board)));

        // High card combos: KJo (K-high) -> Trash, while Ace-high -> Bluff catch / SDV
        var trashCombos = avail.ApplyCardRemoval(CardMask.Empty).Combos.Where(wc => wc.Combo.Card1.Rank == Rank.King && wc.Combo.Card2.Rank == Rank.Queen);
        var kqRange = HandRange.FromCombos(trashCombos);
        Assert.Equal("Trash", HandStrengthClassifier.GetBucketLabel(
            HandStrengthClassifier.InferDominantBucket(kqRange, cats, null, board)));
    }

    [Fact]
    public void EvCalculator_LineComparisonThresholdsAndValueCutAlert_WorkCorrectly()
    {
        // Pot = 10 bb, Hero holds a bluff/weak pair (~15% vs Nuts, ~25% vs Med, ~85% vs Trash)
        var groups = new List<VillainGroupEvInput>
        {
            new("Nuts", HandStrengthBucket.Nuts, WeightInInput: 30, HeroRawEquityPercent: 15.0,
                VillainActionReaction.AutoThreshold, FoldThresholdValue: 300, VillainThresholdUnit.PercentPot),
            new("Main moyenne", HandStrengthBucket.MediumHand, WeightInInput: 40, HeroRawEquityPercent: 30.0,
                VillainActionReaction.AutoThreshold, FoldThresholdValue: 60, VillainThresholdUnit.PercentPot), // Folds vs >= 6 bb (60% pot)
            new("Trash", HandStrengthBucket.Trash, WeightInInput: 30, HeroRawEquityPercent: 85.0,
                VillainActionReaction.AutoThreshold, FoldThresholdValue: 2.5, VillainThresholdUnit.BigBlinds) // Folds vs >= 2.5 bb
        };

        // Against Bet Cher (75% = 7.5 bb): Trash + Main moyenne BOTH fold => %Fold = 70%, Call = ONLY Nuts => Value Cut alert!
        Assert.Equal(VillainActionReaction.Fold, EvCalculator.ResolveReactionForBet(7.5, 10.0, VillainActionReaction.AutoThreshold, 60.0, VillainThresholdUnit.PercentPot));
        Assert.Equal(VillainActionReaction.Call, EvCalculator.ResolveReactionForBet(3.3, 10.0, VillainActionReaction.AutoThreshold, 60.0, VillainThresholdUnit.PercentPot));
        Assert.Equal(VillainActionReaction.Fold, EvCalculator.ResolveReactionForBet(3.3, 10.0, VillainActionReaction.AutoThreshold, 2.5, VillainThresholdUnit.BigBlinds));

        var lines = EvCalculator.CompareLines(10.0, 100.0, 100.0, groups);
        Assert.Equal(5, lines.Count);
        Assert.True(lines[0].IsOptimalValueMax);
        Assert.True(lines[0].IsBestLine);
        Assert.Equal(0.0, lines[1].SizingFractionOfPot, precision: 6);
        Assert.Equal(0.33, lines[2].SizingFractionOfPot, precision: 6);
        Assert.Equal(0.75, lines[3].SizingFractionOfPot, precision: 6);
        Assert.True(lines[4].IsAllIn);
        Assert.Equal(100.0, lines[4].BetBb, precision: 6);

        var betBig = lines[3];
        Assert.Equal(70.0, betBig.FoldPercent, precision: 6);
        Assert.Equal(30.0, betBig.CallPercent, precision: 6);
        Assert.Equal(100.0, betBig.StrongAndNutsShareInCallPercent, precision: 6);
        Assert.True(betBig.IsValueCutRisk);
        Assert.Equal(1, lines.Count(l => l.IsBestLine));

        var custom = EvCalculator.EvaluateCustomSizing(10.0, 100.0, 100.0, groups, 5.0);
        Assert.Equal(0.50, custom.SizingFractionOfPot, precision: 6);
        Assert.Equal(30.0, custom.FoldPercent, precision: 6);
        Assert.Equal(70.0, custom.CallPercent, precision: 6);
    }

    [Fact]
    public void AppSettingsService_DefaultsAndRoundtrip_WorkCorrectly()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"pokev_settings_test_{Guid.NewGuid():N}.json");
        try
        {
            var missing = AppSettingsService.Load(tempPath);
            Assert.False(missing.OpenRangeDnaByDefault);
            Assert.False(missing.ShowEqrFeature);
            var defProfiles = missing.GetEffectiveProfiles();
            Assert.Equal(6, defProfiles.Count);
            Assert.True(defProfiles[0].IsEnabled);  // Reg (Id "Standard")
            Assert.Equal("Reg", defProfiles[0].Name);
            Assert.True(defProfiles[1].IsEnabled);  // Tight
            Assert.True(defProfiles[2].IsEnabled);  // Calling station
            Assert.True(defProfiles[3].IsEnabled);  // Aggro
            Assert.Equal("Aggro", defProfiles[3].Id);
            Assert.False(defProfiles[4].IsEnabled); // Custom1
            Assert.False(defProfiles[5].IsEnabled); // Custom2

            var edited = defProfiles.Select(p => p.Id switch
            {
                "Standard" => p with { TrashFoldPct = 35.0 },
                "Custom1" => p with { Name = "Lag", IsEnabled = true, BluffCatchFoldPct = 70.0 },
                "Custom2" => p with { Name = "Nit", IsEnabled = true, MediumHandFoldPct = 35.0 },
                _ => p
            }).ToList();

            string exported = AppSettingsService.ExportProfilesText(edited);
            Assert.StartsWith("POKEV_PROFILES_V1|", exported);
            Assert.True(AppSettingsService.TryImportProfilesText(exported, out var imported, out string err), err);
            Assert.Equal(35.0, imported.Single(p => p.Id == "Standard").TrashFoldPct, precision: 6);
            Assert.True(imported.Single(p => p.Id == "Custom1").IsEnabled);
            Assert.Equal("Lag", imported.Single(p => p.Id == "Custom1").Name);
            Assert.True(imported.Single(p => p.Id == "Custom2").IsEnabled);
            Assert.Equal("Nit", imported.Single(p => p.Id == "Custom2").Name);

            var custom = new AppUserSettings(OpenRangeDnaByDefault: true, ShowEqrFeature: true, VillainProfiles: edited);
            AppSettingsService.Save(custom, tempPath);

            var loaded = AppSettingsService.Load(tempPath);
            Assert.True(loaded.OpenRangeDnaByDefault);
            Assert.True(loaded.ShowEqrFeature);
            Assert.Equal("Lag", loaded.GetEffectiveProfiles().Single(p => p.Id == "Custom1").Name);
            Assert.True(loaded.GetEffectiveProfiles().Single(p => p.Id == "Custom1").IsEnabled);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    [Fact]
    public void EvCalculator_Raise3xAndAfterVillainDecisions_ComputeExactMath()
    {
        // 1. FirstToAct with 3x Villain raise on pot=5, bet=3 => raiseTotal=9, toCall=6, totalPot=23 => req=6/23=26.087%
        var raiseEv = EvCalculator.Compute(
            potBb: 5.0,
            effectiveStackBb: 100.0,
            betBb: 3.0,
            retainedCombosPercent: 60.0,
            rawEquityPercent: 55.0,
            eqrPercent: 100.0,
            paidByBetterPercent: 20.0,
            raisePercent: 20.0,
            rawEquityVsRaisePercent: 40.0,
            villainRaiseMultiplier: 3.0);

        Assert.Equal(9.0, raiseEv.VillainRaiseTotalBb, precision: 6);
        Assert.Equal(6.0 / 23.0 * 100.0, raiseEv.RequiredRaiseCallEquityPercent, precision: 4);
        Assert.True(raiseEv.ShouldCallVillainRaise); // 40% > 26.09%
        Assert.Equal(0.4 * 14.0 - 0.6 * 9.0, raiseEv.CallRaiseEvBb, precision: 6); // +0.20 bb

        // 2. AfterVillain: Pot = 10, Villain bets 5 bb (50% pot) with Air (Hero eq = 80%, folds to 80% re-raise)
        var afterGroups = new List<VillainGroupEvInput>
        {
            new("Bluff Bet", HandStrengthBucket.Trash, 60, HeroRawEquityPercent: 80.0,
                VillainActionReaction.AutoThreshold, FoldThresholdValue: 70.0, VillainThresholdUnit.PercentPot,
                VillainBetsFirst: true, VillainFirstBetBb: 5.0),
            new("Value Check", HandStrengthBucket.MediumHand, 40, HeroRawEquityPercent: 50.0,
                VillainActionReaction.AutoThreshold, FoldThresholdValue: 100.0, VillainThresholdUnit.PercentPot,
                VillainBetsFirst: false, VillainFirstBetBb: 0.0)
        };

        var facing = EvCalculator.AnalyzeFacingVillainAction(10.0, 100.0, 100.0, afterGroups, out var decisionLines);
        Assert.Equal(60.0, facing.VillainBetFrequencyPercent, precision: 6);
        Assert.Equal(5.0, facing.AverageVillainBetBb, precision: 6);
        Assert.Equal(25.0, facing.RequiredCallEquityPercent, precision: 6); // 5 / (10 + 10) = 25%
        Assert.True(facing.IsCallProfitable); // 80% > 25%
        Assert.Equal(0.8 * 15.0 - 0.2 * 5.0, facing.CallEvBb, precision: 6); // +11.00 bb
        Assert.Equal(6, decisionLines.Count); // MaxEV, Fold, Call, Raise x2.5, Raise x3, All-In
        Assert.True(decisionLines.Last().IsAllIn);
    }

    [Fact]
    public void EvCalculator_InfinityThreshold_Conversion_Cascade_And_MaxEvOptimizer_WorkCorrectly()
    {
        // Threshold <= 0 or Infinity means opponent NEVER folds on any sizing
        Assert.Equal(VillainActionReaction.Call, EvCalculator.ResolveReactionForBet(50.0, 10.0, VillainActionReaction.AutoThreshold, 0.0, VillainThresholdUnit.PercentPot));
        Assert.Equal(VillainActionReaction.Call, EvCalculator.ResolveReactionForBet(50.0, 10.0, VillainActionReaction.AutoThreshold, double.PositiveInfinity, VillainThresholdUnit.BigBlinds));

        // % Pot <-> bb <-> Chips conversion (5/10 and 25/50 blinds)
        Assert.Equal(5.0, EvCalculator.ConvertThresholdValue(50.0, VillainThresholdUnit.PercentPot, VillainThresholdUnit.BigBlinds, 10.0), precision: 6);
        Assert.Equal(50.0, EvCalculator.ConvertThresholdValue(5.0, VillainThresholdUnit.BigBlinds, VillainThresholdUnit.PercentPot, 10.0), precision: 6);
        Assert.Equal(0.0, EvCalculator.ConvertThresholdValue(0.0, VillainThresholdUnit.PercentPot, VillainThresholdUnit.BigBlinds, 10.0));
        Assert.Equal(50.0, EvCalculator.ConvertThresholdValue(5.0, VillainThresholdUnit.BigBlinds, VillainThresholdUnit.Chips, 10.0, bigBlindChips: 10.0), precision: 6);
        Assert.Equal(250.0, EvCalculator.ConvertThresholdValue(50.0, VillainThresholdUnit.PercentPot, VillainThresholdUnit.Chips, 10.0, bigBlindChips: 50.0), precision: 6);
        Assert.Equal(3.0, EvCalculator.ChipsToBb(150.0, bigBlindChips: 50.0), precision: 6);
        Assert.Equal(30.0, EvCalculator.BbToChips(3.0, bigBlindChips: 10.0), precision: 6);
        Assert.Equal(VillainActionReaction.Fold, EvCalculator.ResolveReactionForBet(5.0, 10.0, VillainActionReaction.AutoThreshold, 45.0, VillainThresholdUnit.Chips, bigBlindChips: 10.0));
        Assert.Equal(VillainActionReaction.Call, EvCalculator.ResolveReactionForBet(4.0, 10.0, VillainActionReaction.AutoThreshold, 45.0, VillainThresholdUnit.Chips, bigBlindChips: 10.0));

        // Dynamic multi-street stack & pot cascade
        var cascade = EvCalculator.ComputeMultiStreetStates(
            flopPotBb: 10.0,
            heroFlopStackBb: 100.0,
            villainFlopStackBb: 80.0,
            flopBetBb: 5.0,
            turnBetBb: 12.0,
            riverBetBb: 20.0);
        Assert.Equal(80.0, cascade.Flop.EffectiveStackBb, precision: 6);
        Assert.Equal(20.0, cascade.Turn.PotBb, precision: 6);
        Assert.Equal(95.0, cascade.Turn.HeroStackBb, precision: 6);
        Assert.Equal(75.0, cascade.Turn.VillainStackBb, precision: 6);
        Assert.Equal(75.0, cascade.Turn.EffectiveStackBb, precision: 6);
        Assert.Equal(44.0, cascade.River.PotBb, precision: 6);
        Assert.Equal(63.0, cascade.River.EffectiveStackBb, precision: 6);

        // Max-EV optimizer picks optimal threshold/all-in sizing vs calling station / mixed groups
        var valueTargetGroups = new List<VillainGroupEvInput>
        {
            new("Main faible", HandStrengthBucket.MediumHand, WeightInInput: 80, HeroRawEquityPercent: 85.0,
                VillainActionReaction.AutoThreshold, FoldThresholdValue: 120.0, VillainThresholdUnit.PercentPot),
            new("Nuts", HandStrengthBucket.Nuts, WeightInInput: 20, HeroRawEquityPercent: 10.0,
                VillainActionReaction.AutoThreshold, FoldThresholdValue: 0.0, VillainThresholdUnit.PercentPot) // Infinity = never folds
        };

        // Just below 120% pot (e.g. 11.95 bb on 10 bb pot) extracts max value from Main faible before it folds!
        var optimal = EvCalculator.OptimizeMaxEvSizing(10.0, 50.0, 100.0, valueTargetGroups);
        Assert.True(optimal.OptimalBetBb > 7.5 && optimal.OptimalBetBb <= 12.0);
        Assert.True(optimal.MaxEvBb > 5.0);
    }

    [Fact]
    public void EvCalculator_PaidByBetterShare_ComputesExactRatioOnConcreteBoard()
    {
        var board = Card.ParseCards("Ah Kd 7c 4s 2d");
        var hero = RangeParser.Parse("AQo").ApplyCardRemoval(CardMask.FromCards(board));
        var strongRange = RangeParser.Parse("AA,KK,AKo").ApplyCardRemoval(CardMask.FromCards(board));
        var mixedRange = RangeParser.Parse("AA,JT").ApplyCardRemoval(CardMask.FromCards(board));

        double vsAllBetter = EvCalculator.ComputePaidByBetterShare(hero, strongRange, board);
        double vsMixed = EvCalculator.ComputePaidByBetterShare(hero, mixedRange, board);

        Assert.Equal(1.0, vsAllBetter, precision: 6);
        Assert.True(vsMixed > 0.0 && vsMixed < 0.5);
    }

    [Fact]
    public void ProbabilisticFrequency_Blockers_NutsInfinity_And_MultiCategoryFilters_WorkCorrectly()
    {
        // 1. Nuts default fold threshold is 0 (represented as Infinity ∞, never folds)
        Assert.Equal(0.0, HandStrengthClassifier.GetDefaultFoldThresholdPercentPot(HandStrengthBucket.Nuts));

        // 2. Probabilistic weight on AA (50%:AA = 6 combos each weighted 0.5 => total weight 3.0) + blockers on QQ (Qh Qd)
        var range = RangeParser.Parse("50%:AA, QQ, AQo");
        var blocked = CardMask.FromCards(Card.ParseCards("Qh Qd"));
        var afterRemoval = range.ApplyCardRemoval(blocked);
        var matrix = HandMatrix.FromRange(afterRemoval);

        var aa = matrix[0, 0];
        Assert.Equal(6, aa.ActiveCombos);
        Assert.Equal(3.0, aa.TotalWeight, precision: 6);
        Assert.Equal(0.5, aa.HandFrequency, precision: 6);

        var qq = matrix[2, 2];
        Assert.Equal(1, qq.ActiveCombos); // Only QsQc survives Qh Qd removal
        Assert.Equal(1.0, qq.HandFrequency, precision: 6);

        var aqo = matrix[2, 0];
        Assert.Equal(6, aqo.ActiveCombos); // 6 out of 12 offsuit combos survive Qh Qd blockers

        // 3. StreetFilterEvaluator: cumulative combo.Weight * filterFreq + Inactive skipping + OutsideFilters pass mode
        var board = Card.ParseCards("Kd 7s 2s");
        var evalInput = RangeParser.Parse("50%:AA, 9s8s, 9h8h").ApplyCardRemoval(CardMask.FromCards(board));
        var cats = PostflopAnalyzer.Analyze(evalInput, board).MadeHands
            .Concat(PostflopAnalyzer.Analyze(evalInput, board).Draws)
            .ToList();

        var filterDefs = new[]
        {
            new ColorFilterDefinition(0, "Nuts/Sets", new HashSet<string> { "overpair" }, new HashSet<short>(), new HashSet<short>(), false, WeightPercent: 50.0, IsEnabled: true),
            new ColorFilterDefinition(1, "Inactif", new HashSet<string> { "flush_draw" }, new HashSet<short>(), new HashSet<short>(), false, WeightPercent: 100.0, IsEnabled: false)
        };

        var resFiltered = StreetFilterEvaluator.Evaluate(evalInput, cats, filterDefs, FilterPassMode.OnlyFiltered);
        Assert.Equal(1.5, resFiltered.Filters[0].AssignedWeight, precision: 6); // 50%:AA (3.0) * 50% filter = 1.5
        Assert.Equal(1.0, resFiltered.Filters[1].AssignedWeight, precision: 6); // Inactive filter stays displayed!
        Assert.Equal(evalInput.TotalWeight, resFiltered.Filters.Sum(f => f.AssignedWeight) + resFiltered.UnassignedRange.TotalWeight, precision: 6);
        Assert.Equal(1.5, resFiltered.RetainedUnionRange.TotalWeight, precision: 6); // Only active filters pass in OnlyFiltered

        var resOutside = StreetFilterEvaluator.Evaluate(evalInput, cats, filterDefs, FilterPassMode.OutsideFilters);
        // OutsideFilters allows unassigned hands PLUS Inactive filter hands (9s8s) to pass to next street (5.0 - 1.5 = 3.5)!
        Assert.Equal(resFiltered.UnassignedRange.TotalWeight + 1.0, resOutside.RetainedUnionRange.TotalWeight, precision: 6);
    }

    [Fact]
    public void TwoPairIsNutsWhenNoFullFlushStraight_And_PriorityLockPreservesOtherFilterCombos()
    {
        // 1. Dry rainbow disconnected flop Kh 7d 2c: no straight, flush, full house, or quads in standard ranges => two_pair is Nuts!
        var dryBoard = Card.ParseCards("Kh 7d 2c");
        var dryRange = RangeParser.Parse("AA, AK, K7s, AQo").ApplyCardRemoval(CardMask.FromCards(dryBoard));
        var dryPost = PostflopAnalyzer.Analyze(dryRange, dryBoard);
        var dryCats = dryPost.MadeHands.Concat(dryPost.Draws).ToList();
        var dryBuckets = HandStrengthClassifier.BuildComboBucketMap(dryRange, dryCats, dryBoard);

        foreach (var wc in dryRange.Combos)
        {
            if (wc.Combo.Card1.Rank == Rank.King && wc.Combo.Card2.Rank == Rank.Seven)
            {
                Assert.Equal(HandStrengthBucket.Nuts, dryBuckets[wc.Combo.Id]);
            }
        }

        // 2. Priority lock & Q9s 3-combo scenario:
        // On As 7s 2d, Qs9s has a flush draw while Qh9h, Qd9d, Qc9c do not.
        // If Filter 1 (index 1, PriorityOrder = 1) takes Flush Draw -> Qs9s is locked in Filter 1.
        // Filter 0 (index 0, PriorityOrder = 2, Reversed Trash) gets ONLY the 3 non-draw Q9s combos (never steals Qs9s!).
        var wetBoard = Card.ParseCards("As 7s 2d");
        var q9Input = RangeParser.Parse("AA, Q9s").ApplyCardRemoval(CardMask.FromCards(wetBoard));
        var wetPost = PostflopAnalyzer.Analyze(q9Input, wetBoard);
        var wetCats = wetPost.MadeHands.Concat(wetPost.Draws).ToList();

        var q9Excluded = new HashSet<short>();
        var f1Call = new ColorFilterDefinition(1, "Call", new HashSet<string> { "flush_draw" }, new HashSet<short>(), new HashSet<short>(), false, 100.0, true, PriorityOrder: 1);
        var f0Trash = new ColorFilterDefinition(0, "Trash", new HashSet<string> { "set" }, q9Excluded, new HashSet<short>(), IsReversed: true, 100.0, true, PriorityOrder: 2);

        var eval1 = StreetFilterEvaluator.Evaluate(q9Input, wetCats, [f0Trash, f1Call]);
        var qs9s = Combo.Parse("Qs9s");
        Assert.True(eval1.Filters[1].AssignedRange.Contains(qs9s)); // Index 1 (Call) keeps Qs9s despite higher array index!
        Assert.False(eval1.Filters[0].AssignedRange.Contains(qs9s));
        Assert.Equal(3, eval1.Filters[0].AssignedRange.Count); // Qh9h, Qd9d, Qc9c

        // Clicking Q9s in Filter 0 removes the 3 unlocked combos while Qs9s stays in Call; re-clicking restores the 3 combos
        foreach (var wc in eval1.Filters[0].AssignedRange.Combos)
        {
            q9Excluded.Add(wc.Combo.Id); // Exclude from Trash (Reversed => ManualIncluded in raw)
        }
        var f0Removed = f0Trash with { ManualIncludedComboIds = q9Excluded };
        var eval2 = StreetFilterEvaluator.Evaluate(q9Input, wetCats, [f0Removed, f1Call]);
        Assert.Equal(0, eval2.Filters[0].AssignedRange.Count);
        Assert.True(eval2.Filters[1].AssignedRange.Contains(qs9s));

        q9Excluded.Clear();
        var eval3 = StreetFilterEvaluator.Evaluate(q9Input, wetCats, [f0Trash, f1Call]);
        Assert.Equal(3, eval3.Filters[0].AssignedRange.Count);
        Assert.True(eval3.Filters[1].AssignedRange.Contains(qs9s));
    }

    [Fact]
    public void SelectedWholeCategory_CannotBeManuallyExcluded_AndRetainsClubTT()
    {
        // On Kc 7d 2s, TT is mid_pair AND Tc* combos are also in backdoor_fd (clubs).
        // When top_pair/mid_pair/underpair are selected as whole categories in a non-reversed filter,
        // manual exclusion cannot remove TcTh from that filter.
        var board = Card.ParseCards("Kc 7d 2s");
        var input = RangeParser.Parse("TT, AKs").ApplyCardRemoval(CardMask.FromCards(board));
        var post = PostflopAnalyzer.Analyze(input, board);
        var cats = post.MadeHands.Concat(post.Draws).ToList();

        var tcTh = Combo.Parse("TcTh");
        var manualExcl = new HashSet<short> { tcTh.Id };
        var def = new ColorFilterDefinition(
            1,
            "Pairs",
            new HashSet<string> { "top_pair", "mid_pair", "underpair" },
            new HashSet<short>(),
            manualExcl,
            IsReversed: false,
            WeightPercent: 100.0,
            IsEnabled: true,
            PriorityOrder: 1);

        var res = StreetFilterEvaluator.Evaluate(input, cats, [def]);
        Assert.True(res.Filters[0].AssignedRange.Contains(tcTh));
        Assert.Equal(6, input.Combos.Count(wc => wc.Combo.Card1.Rank == Rank.Ten && wc.Combo.Card2.Rank == Rank.Ten));
        Assert.Equal(6, res.Filters[0].AssignedRange.Combos.Count(wc => wc.Combo.Card1.Rank == Rank.Ten && wc.Combo.Card2.Rank == Rank.Ten));
    }
}
