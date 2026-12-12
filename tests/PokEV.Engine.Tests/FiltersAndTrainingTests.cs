using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;

namespace PokEV.Engine.Tests;

public class FiltersAndTrainingTests
{
    [Theory]
    [InlineData("two_pair_plus")]
    [InlineData("river_two_pair_plus")]
    [InlineData("river_trips_plus")]
    [InlineData("river_full_plus")]
    [InlineData("river_flush")]
    public void TwoPairPlusSelections_AreNeverNamedTrash(string key)
    {
        var board = Card.ParseCards("Qs 9h 4d");
        var range = RangeParser.Parse("72o, 83o, 65s");
        var analysis = PostflopAnalyzer.Analyze(range, board);
        var cats = analysis.MadeHands.Concat(analysis.Draws).ToList();

        // The combos are air on this flop, but the filter was built from a "Double Paire+" style key.
        var bucket = HandStrengthClassifier.InferDominantBucket(range, cats, new HashSet<string> { key }, board);

        Assert.NotEqual(HandStrengthBucket.Trash, bucket);
        Assert.True(bucket is HandStrengthBucket.Nuts or HandStrengthBucket.StrongHand);
    }

    [Fact]
    public void IsolatedCategoryFrequency_ScalesOnlyThatCategoryInsideTheFilter()
    {
        var board = Card.ParseCards("Qs 9h 4d");
        var range = RangeParser.Parse("QQ, AQs, 99");
        var analysis = PostflopAnalyzer.Analyze(range, board);
        var cats = analysis.MadeHands.Concat(analysis.Draws).ToList();
        var keys = new HashSet<string> { "set", "top_pair" };

        var full = new ColorFilterDefinition(0, "Value", keys, new HashSet<short>(), new HashSet<short>(), false);
        var halfTopPair = full with { CategoryWeightPercents = new Dictionary<string, double> { ["top_pair"] = 50.0 } };

        var a = StreetFilterEvaluator.Evaluate(range, cats, [full]).Filters[0];
        var b = StreetFilterEvaluator.Evaluate(range, cats, [halfTopPair]).Filters[0];

        double setW = cats.Single(c => c.Key == "set").MatchingCombos.Count;
        double tpW = cats.Single(c => c.Key == "top_pair").MatchingCombos.Count;
        Assert.Equal(setW + tpW, a.AssignedWeight, precision: 6);
        Assert.Equal(setW + tpW * 0.5, b.AssignedWeight, precision: 6);
    }

    [Fact]
    public void GtoReferenceRanges_ParseAndHaveRealisticWidth()
    {
        foreach (var p in PresetRanges.All)
        {
            Assert.False(p.ToHandRange().IsEmpty, p.Id);
        }

        // Open BTN ≥ 50 % hands ~ 50 % of combos, BB defence vs BTN wider still.
        Assert.InRange(PresetRanges.Get("rfi-btn").Percentage, 44.0, 56.0);
        Assert.InRange(PresetRanges.Get("bb-call-btn").Percentage, 48.0, 64.0);
        Assert.Equal(PresetRanges.BtnOpenGto, AutoRangeLibrary.CreateDefault().ResolveRangeText(GameFormat.CashGame, 100, AutoPlayerRole.Opener, "BTN", "Open Raise Standard"));

        // Hand-picked checks against the requested chart.
        var btn = PresetRanges.Get("rfi-btn").ToHandRange();
        Assert.Equal(1.0, btn.GetWeight(Combo.Parse("Kh5c")), precision: 6);  // K5o+
        Assert.Equal(0.5, btn.GetWeight(Combo.Parse("Jh3h")), precision: 6);  // 50 % J3s
        Assert.Equal(0.0, btn.GetWeight(Combo.Parse("Th2c")), precision: 6);
    }

    [Fact]
    public void Training_DrawsGtoAndShortStackSpots()
    {
        var service = new TrainingQuizService(AutoRangeLibrary.CreateDefault(), seed: 7);
        var titles = new HashSet<string>();
        for (int i = 0; i < 16; i++)
        {
            var q = service.GenerateQuestion(TrainingMode.Equity, EquityQuestionScope.PreflopOnly, i);
            Assert.InRange(q.ActualPercent, 0.0, 100.0);
            titles.Add(q.SpotTitle + " | " + q.SpotSubtitle);
        }

        Assert.Contains(titles, t => t.Contains("GTO"));
        Assert.Contains(titles, t => t.Contains("Short stack"));
    }
}

public class PreflopAndReactionChainTests
{
    [Fact]
    public void PreflopPlan_BtnOpenBbCall_PotStacksRangesAndPosition()
    {
        var lib = AutoRangeLibrary.CreateDefault();
        var plan = PreflopSpotPlanner.Build(lib, GameFormat.CashGame, 100, "BTN", "BB", PreflopLine.OpenCall);

        Assert.Equal(5.5, plan.PotBb, precision: 6);          // 2.5 + 2.5 + SB 0.5 dead
        Assert.Equal(97.5, plan.HeroStackBb, precision: 6);
        Assert.True(plan.HeroInPosition);
        Assert.Equal(lib.ResolveRangeText(GameFormat.CashGame, 100, AutoPlayerRole.Opener, "BTN", "Open Raise Standard"), plan.HeroRangeText);
        Assert.Equal(lib.ResolveRangeText(GameFormat.CashGame, 100, AutoPlayerRole.Defender, "BB", "Defend BB"), plan.VillainRangeText);
    }

    [Fact]
    public void PreflopPlan_ThreeBetPot_OutOfPositionSizingAndDeadBlinds()
    {
        var plan = PreflopSpotPlanner.Build(AutoRangeLibrary.CreateDefault(), GameFormat.CashGame, 100, "CO", "SB", PreflopLine.ThreeBetCall);
        Assert.Equal(2 * 10.0 + 1.0, plan.PotBb, precision: 6); // SB 3-bets 4x 2.5 = 10, CO calls, BB dead
        Assert.Equal(90.0, plan.VillainStackBb, precision: 6);
        Assert.True(plan.HeroInPosition);
        Assert.Throws<ArgumentException>(() => PreflopSpotPlanner.Build(AutoRangeLibrary.CreateDefault(), GameFormat.CashGame, 100, "BB", "BB", PreflopLine.OpenCall));
    }

    [Fact]
    public void ReactionChain_RemovesFoldersAndRaisers_KeepsCallers()
    {
        var board = Card.ParseCards("Qs 9h 4d");
        var range = RangeParser.Parse("99, AQs, 72o");
        var analysis = PostflopAnalyzer.Analyze(range, board);
        var cats = analysis.MadeHands.Concat(analysis.Draws).ToList();
        var input = range.ApplyCardRemoval(CardMask.FromCards(board));
        var reg = AppSettingsService.CreateDefaultProfiles().First(p => p.Id == "Standard");

        var r = VillainReactionFilter.Apply(input, cats, board, reg, betPctPot: 50.0);

        Assert.Equal(r.InputWeight, r.FoldWeight + r.CallWeight + r.RaiseWeight, precision: 6);
        Assert.Equal(r.CallWeight, r.ContinuingRange.TotalWeight, precision: 6);
        Assert.Equal(0.0, r.ContinuingRange.GetWeight(Combo.Parse("7h2c")), precision: 6);  // trash folds to 50 % (threshold 20 %)
        Assert.True(r.ContinuingRange.GetWeight(Combo.Parse("9c9d")) < 1.0);                // sets raise part of the time
        Assert.True(r.ContinuingRange.GetWeight(Combo.Parse("AhQh")) > 0.0);                // top pair calls

        var check = VillainReactionFilter.Apply(input, cats, board, reg, betPctPot: 0.0);
        Assert.Equal(input.TotalWeight, check.ContinuingRange.TotalWeight, precision: 6);
    }
}
