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

        Assert.Equal([10, 25, 50, 100], AutoRangeLibrary.GetStackDepths(GameFormat.CashGame));
        Assert.Equal([10, 25, 50, 100], AutoRangeLibrary.GetStackDepths(GameFormat.Mtt));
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
}
