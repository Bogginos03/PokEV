using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Equity;
using PokEV.Engine.Evaluation;
using PokEV.Engine.Ranges;
using PokEV.Engine.Theming;

namespace PokEV.Engine.Tests;

/// <summary>
/// Reliability checks for equity / EV / villain models, plus hotness, shortcuts and theme contrast.
/// The critical review of what these numbers can and cannot tell is in docs/analyse-critique.md.
/// </summary>
public class ReliabilityAndModelTests
{
    private static readonly EquityOptions ForceExact = new() { ExactRunoutThreshold = 3_000_000, UseParallel = true };

    // ---------- 4. Equity reliability ----------

    [Fact]
    public void MonteCarlo_StaysWithinFourStandardErrorsOfExactEnumeration()
    {
        var spots = new (string Hero, string Villain, string Board)[]
        {
            ("AhAs", "KdKc", ""),            // preflop, 1 712 304 runouts
            ("AhKh", "QsQd", ""),
            ("JsTs", "AcKd", "9s8d2c"),      // flop: open-ended + backdoors vs overcards
            ("AA,KK,AKs", "QQ-99,AQs", "Ts6d2c") // range vs range with card removal
        };

        foreach (var (hero, villain, board) in spots)
        {
            var exact = EquityCalculator.Calculate([hero, villain], board, null, ForceExact);
            var mc = EquityCalculator.Calculate([hero, villain], board, null,
                new EquityOptions { ExactRunoutThreshold = 0, MonteCarloSamples = 400_000, Seed = 42 });

            Assert.Equal(CalculationMode.Exact, exact.Mode);
            Assert.Equal(CalculationMode.MonteCarlo, mc.Mode);
            Assert.Equal(0.0, exact.Players[0].StandardError);

            double se = mc.Players[0].StandardError;
            Assert.InRange(se, 1e-4, 0.001); // 400k samples: SE <= 0.08 pt
            Assert.True(Math.Abs(mc.Players[0].Equity - exact.Players[0].Equity) < 4 * se,
                $"{hero} vs {villain} [{board}]: MC {mc.Players[0].Equity:P3} vs exact {exact.Players[0].Equity:P3} (SE {se:P3})");
        }
    }

    [Fact]
    public void Turn_FlushDrawPlusGutshotVsSet_MatchesHandCountedOuts()
    {
        // Board 2h 7h Tc Ks, hero AhQh vs TdTs (set). 44 unseen rivers.
        // Hero wins with 7 hearts (3h 4h 5h 6h 8h 9h Jh; Th gives villain quads, Kh a full house)
        // and Jc Jd Js (broadway). 10 outs → 10/44.
        var res = EquityCalculator.Calculate(["AhQh", "TdTs"], "2h7hTcKs", null, ForceExact);
        Assert.Equal(CalculationMode.Exact, res.Mode);
        Assert.Equal(44, res.RunoutsEvaluated);
        Assert.Equal(10.0 / 44.0, res.Players[0].Equity, precision: 12);
        Assert.Equal(0.0, res.Players[0].TieRate);
    }

    [Fact]
    public void BoardPlays_EveryoneSplits_IncludingThreeWay()
    {
        var royal = EquityCalculator.Calculate(["2c3d", "4h5s"], "AsKsQsJsTs", null, ForceExact);
        Assert.All(royal.Players, p =>
        {
            Assert.Equal(1.0, p.TieRate, precision: 12);
            Assert.Equal(0.5, p.Equity, precision: 12);
        });

        var threeWay = EquityCalculator.Calculate(["2c2d", "3c3d", "4c4d"], "AcKdQhJsTc", null, ForceExact);
        Assert.All(threeWay.Players, p => Assert.Equal(1.0 / 3.0, p.Equity, precision: 12));
    }

    [Fact]
    public void Blockers_WeightOpponentCombosByWhatIsLeft()
    {
        // Hero AhAd leaves villain 1 AA combo (AsAc) and 6 KK combos: the range result must be the 1:6 mix.
        const string board = "2c7d9s";
        double vsRange = EquityCalculator.Calculate(["AhAd", "AA,KK"], board, null, ForceExact).Players[0].Equity;
        double vsAA = EquityCalculator.Calculate(["AhAd", "AsAc"], board, null, ForceExact).Players[0].Equity;
        double vsKK = EquityCalculator.Calculate(["AhAd", "KK"], board, null, ForceExact).Players[0].Equity;

        Assert.Equal((1 * vsAA + 6 * vsKK) / 7.0, vsRange, precision: 9);
        Assert.NotEqual((vsAA + vsKK) / 2.0, vsRange, precision: 3);

        // Board / dead card removal on the counts themselves.
        Assert.Equal(3, RangeParser.Parse("AA").ApplyCardRemoval(CardMask.FromCards(Card.ParseCards("As"))).Count);
        Assert.Equal(3, RangeParser.Parse("AKs").ApplyCardRemoval(CardMask.FromCards(Card.ParseCards("Ks"))).Count);
        Assert.Equal(9, RangeParser.Parse("AKo").ApplyCardRemoval(CardMask.FromCards(Card.ParseCards("Ks"))).Count);
    }

    // ---------- 5. EV model ----------

    [Fact]
    public void EvBreakdown_HandComputedExample_AndFoldToRaiseCostsEquityDenial()
    {
        // Pot 10, bet 5, villain folds 40 %, calls 50 %, raises 10 % to 15.
        // Eq vs callers 40 %, vs raisers 20 %: calling the raise is worth 0.2*25 - 0.8*15 = -7 < -5 → fold.
        var b = EvCalculator.BuildBreakdown(10, 5, 40, 50, 10, 0.40, 0.20, 15, 0.35);

        Assert.False(b.HeroCallsRaise);
        Assert.Equal(4.0, b.FoldEquityBb, 9);             // 0.4 * 10
        Assert.Equal(2.2, b.PotEquityBb, 9);              // (0.5*0.4 + 0.1*0.2) * 10
        Assert.Equal(1.0, b.ValueBb, 9);                  // 0.5 * 0.4 * 5
        Assert.Equal(-2.0, b.ValueCutBb, 9);              // -0.5*0.6*5 - 0.1*5
        Assert.Equal(-0.2, b.EquityDenialBb, 9);          // -0.1 * 0.2 * 10
        Assert.Equal(5.0, b.TotalEvBb, 9);
        Assert.Equal(3.5, b.CheckEvBb, 9);
        Assert.Equal(1.5, b.GainVsCheckBb, 9);

        // Same as the textbook formula f*P + c*(eq(P+B) - (1-eq)B) + r*(-B).
        Assert.Equal(0.4 * 10 + 0.5 * (0.4 * 15 - 0.6 * 5) + 0.1 * -5, b.TotalEvBb, 9);
    }

    [Fact]
    public void EvBreakdown_AlwaysSumsToTheEvUsedEverywhere()
    {
        var rng = new Random(7);
        for (int i = 0; i < 500; i++)
        {
            double pot = 1 + rng.NextDouble() * 50, stack = 5 + rng.NextDouble() * 150, bet = rng.NextDouble() * pot * 2;
            double ret = rng.NextDouble() * 100, raise = rng.NextDouble() * ret;
            var s = EvCalculator.Compute(pot, stack, bet, ret, rng.NextDouble() * 100, 100, 0, raise, rng.NextDouble() * 100, 3.0);
            var bd = s.Breakdown!;
            Assert.Equal(bd.FoldEquityBb + bd.PotEquityBb + bd.ValueBb + bd.ValueCutBb + bd.EquityDenialBb, bd.TotalEvBb, 9);
            Assert.Equal(s.BetEvBb, bd.TotalEvBb, 9);
            Assert.True(bd.ValueCutBb <= 1e-12 && bd.EquityDenialBb <= 1e-12 && bd.FoldEquityBb >= -1e-12);
        }
    }

    [Fact]
    public void AutoGroups_SplitContinuingWeightBetweenCallAndRaise()
    {
        var groups = new List<VillainGroupEvInput>
        {
            new("Nuts", HandStrengthBucket.Nuts, 30, 10, VillainActionReaction.AutoThreshold, 0, VillainThresholdUnit.PercentPot, RaiseFrequency: 0.5),
            new("Air", HandStrengthBucket.Trash, 70, 90, VillainActionReaction.AutoThreshold, 20, VillainThresholdUnit.PercentPot, RaiseFrequency: 0.2)
        };

        // 50 % pot: air folds (threshold 20 %), nuts continue and raise half the time.
        var line = EvCalculator.EvaluateCustomSizing(10, 100, 100, groups, 5);
        Assert.Equal(70.0, line.FoldPercent, 6);
        Assert.Equal(15.0, line.CallPercent, 6);
        Assert.Equal(15.0, line.RaisePercent, 6);
        Assert.NotNull(line.Breakdown);
        Assert.Equal(line.EvBb, line.Breakdown!.TotalEvBb, 9);

        // 10 % pot: nobody folds, air raises 20 % of the time.
        var small = EvCalculator.EvaluateCustomSizing(10, 100, 100, groups, 1);
        Assert.Equal(0.0, small.FoldPercent, 6);
        Assert.Equal(15.0 + 14.0, small.RaisePercent, 6);
    }

    // ---------- 4. Villain profiles ----------

    private static VillainProfilePreset P(string id) => AppSettingsService.CreateDefaultProfiles().Single(p => p.Id == id);

    private static double Inf(double threshold) => threshold <= 0.0 ? double.PositiveInfinity : threshold;

    [Fact]
    public void Profiles_DefaultIsReg_AndValuesAreOrderedPerBucket()
    {
        Assert.Equal("Reg", AppSettingsService.CreateDefaultProfiles()[0].Name);

        foreach (HandStrengthBucket b in Enum.GetValues<HandStrengthBucket>())
        {
            double tight = Inf(P("Tight").GetThresholdForBucket(b));
            double reg = Inf(P("Standard").GetThresholdForBucket(b));
            double aggro = Inf(P("Aggro").GetThresholdForBucket(b));
            double station = Inf(P("CallingStation").GetThresholdForBucket(b));
            Assert.True(tight <= reg && reg <= aggro && aggro <= station, $"fold thresholds out of order for {b}");

            double rTight = P("Tight").GetRaisePercentForBucket(b);
            double rReg = P("Standard").GetRaisePercentForBucket(b);
            double rAggro = P("Aggro").GetRaisePercentForBucket(b);
            double rStation = P("CallingStation").GetRaisePercentForBucket(b);
            Assert.True(rTight <= rReg && rReg <= rAggro && rStation <= rReg, $"raise shares out of order for {b}");
        }

        // Tight raises for value only; the calling station never folds a medium hand to a pot-sized bet.
        foreach (var b in new[] { HandStrengthBucket.MediumHand, HandStrengthBucket.BluffCatchSdv, HandStrengthBucket.Draw, HandStrengthBucket.Trash })
        {
            Assert.Equal(0.0, P("Tight").GetRaisePercentForBucket(b));
        }

        Assert.Equal(0.0, VillainProfileModel.GetResponse(P("CallingStation"), HandStrengthBucket.MediumHand).At(100).Fold);
    }

    [Fact]
    public void Profiles_RangeFrequencies_AreCoherentAcrossSizingsAndPositions()
    {
        // A typical flop range for a defender: few nuts, lots of medium / air.
        var mix = new Dictionary<HandStrengthBucket, double>
        {
            [HandStrengthBucket.Nuts] = 6,
            [HandStrengthBucket.StrongHand] = 9,
            [HandStrengthBucket.MediumHand] = 22,
            [HandStrengthBucket.BluffCatchSdv] = 15,
            [HandStrengthBucket.Draw] = 14,
            [HandStrengthBucket.Trash] = 34
        };

        foreach (double size in new[] { 33.0, 75.0, 150.0 })
        {
            var tight = VillainProfileModel.GetRangeFrequencies(P("Tight"), mix, size);
            var reg = VillainProfileModel.GetRangeFrequencies(P("Standard"), mix, size);
            var aggro = VillainProfileModel.GetRangeFrequencies(P("Aggro"), mix, size);
            var station = VillainProfileModel.GetRangeFrequencies(P("CallingStation"), mix, size);

            foreach (var f in new[] { tight, reg, aggro, station })
            {
                Assert.Equal(1.0, f.Fold + f.Call + f.Raise, 9);
            }

            Assert.True(tight.Fold >= reg.Fold && reg.Fold >= aggro.Fold && aggro.Fold >= station.Fold, $"fold order at {size}% pot");
            Assert.True(aggro.Raise > reg.Raise && reg.Raise >= station.Raise, $"raise order at {size}% pot");
        }

        // Fold frequency never decreases with sizing; the station folds clearly less than the reg to big bets.
        double prev = -1;
        foreach (double size in new[] { 10.0, 25.0, 50.0, 75.0, 100.0, 150.0, 200.0 })
        {
            double fold = VillainProfileModel.GetRangeFrequencies(P("Standard"), mix, size).Fold;
            Assert.True(fold >= prev);
            prev = fold;
        }

        double regBig = VillainProfileModel.GetRangeFrequencies(P("Standard"), mix, 150).Fold;
        double stationBig = VillainProfileModel.GetRangeFrequencies(P("CallingStation"), mix, 150).Fold;
        Assert.True(regBig - stationBig >= 0.2, $"station should fold far less to 150% pot ({stationBig:P0} vs {regBig:P0})");

        // Position: in position villain folds later and raises less than out of position.
        var ip = VillainProfileModel.GetResponse(P("Standard"), HandStrengthBucket.MediumHand, villainInPosition: true);
        var oop = VillainProfileModel.GetResponse(P("Standard"), HandStrengthBucket.MediumHand, villainInPosition: false);
        Assert.True(ip.FoldThresholdPctPot > oop.FoldThresholdPctPot);
        var ipNuts = VillainProfileModel.GetResponse(P("Standard"), HandStrengthBucket.Nuts, villainInPosition: true);
        var oopNuts = VillainProfileModel.GetResponse(P("Standard"), HandStrengthBucket.Nuts, villainInPosition: false);
        Assert.True(ipNuts.RaiseFraction < oopNuts.RaiseFraction);
        Assert.True(ipNuts.NeverFolds);

        Assert.True(TablePositions.IsInPosition("BTN", "BB"));
        Assert.False(TablePositions.IsInPosition("SB", "BB"));
        Assert.Null(TablePositions.IsInPosition("BTN", "BTN"));
    }

    [Fact]
    public void Profiles_ExportImportKeepsRaiseShares_AndOldSixValueTextStillImports()
    {
        var edited = AppSettingsService.CreateDefaultProfiles()
            .Select(p => p.Id == "Aggro" ? p with { DrawRaisePct = 42.0 } : p)
            .ToList();
        string text = AppSettingsService.ExportProfilesText(edited);
        Assert.True(AppSettingsService.TryImportProfilesText(text, out var back, out string err), err);
        Assert.Equal(42.0, back.Single(p => p.Id == "Aggro").GetRaisePercentForBucket(HandStrengthBucket.Draw), 6);

        Assert.True(AppSettingsService.TryImportProfilesText("POKEV_PROFILES_V1|Standard:Standard:1:0,150,65,40,75,20", out var old, out err), err);
        var reg = old.Single(p => p.Id == "Standard");
        Assert.Equal("Reg", reg.Name); // old default name follows the rename
        Assert.Equal(35.0, reg.GetRaisePercentForBucket(HandStrengthBucket.Nuts), 6);
    }

    // ---------- 3. Hotness ----------

    [Fact]
    public void Hotness_ClassifiesRangeOnDryFlop_WithCombosAndHeat()
    {
        var range = RangeParser.Parse("AA,KK,AK,77,QJs,T9s");
        var res = HotnessAnalyzer.Analyze(range, Card.ParseCards("Kh7d2c"));

        Assert.Equal(32, res.AvailableCombos);
        Assert.Equal(6, res[HotnessGroup.TwoPairPlus].ComboCount); // KK set (3) + 77 set (3)
        Assert.Equal(6, res[HotnessGroup.Overpair].ComboCount);    // AA
        Assert.Equal(12, res[HotnessGroup.TopPair].ComboCount);    // AK without the Kh
        Assert.Equal(6, res[HotnessGroup.Backdoor].ComboCount);    // QJs / T9s in h, d, c
        Assert.Equal(2, res[HotnessGroup.Air].ComboCount);         // QsJs, Ts9s
        Assert.Equal(100.0, res.Rows.Sum(r => r.Percentage), 6);

        Assert.Equal(1.0, res.CellHeat[1, 1]!.Value, 9);  // KK
        Assert.Equal(0.85, res.CellHeat[0, 0]!.Value, 9); // AA
        Assert.Null(res.CellHeat[12, 12]);                // 22 not in range
    }

    [Fact]
    public void Hotness_BoardPairAloneIsNotAMadeHand()
    {
        var res = HotnessAnalyzer.Analyze(RangeParser.Parse("AQo,55"), Card.ParseCards("KhKd5c"));
        Assert.Equal(12, res[HotnessGroup.Air].ComboCount);         // AQo: no pair of its own, Q below K
        Assert.Equal(3, res[HotnessGroup.TwoPairPlus].ComboCount);  // 55: full house
        Assert.Equal(0, res[HotnessGroup.WeakPair].ComboCount);
    }

    // ---------- 1. Shortcuts ----------

    [Fact]
    public void Shortcuts_NormalizeResolveAndDetectConflicts()
    {
        Assert.Equal("Ctrl+Z", ShortcutMap.Normalize(" ctrl + z "));
        Assert.Equal("Ctrl+Shift+Alt+S", ShortcutMap.Normalize("alt+shift+ctrl+s"));
        Assert.Equal("Escape", ShortcutMap.Normalize("esc"));
        Assert.Null(ShortcutMap.Normalize("Ctrl+"));
        Assert.Null(ShortcutMap.Normalize("A+B"));

        var defaults = ShortcutMap.Resolve(null);
        Assert.Empty(ShortcutMap.FindConflicts(defaults));
        Assert.Equal(ShortcutMap.Actions.Count, defaults.Count);

        var edited = ShortcutMap.Resolve(new Dictionary<string, string> { ["hotness"] = "p", ["redo"] = "", ["undo"] = "nonsense+" });
        Assert.Equal("P", edited["hotness"]);
        Assert.Equal(string.Empty, edited["redo"]);   // explicitly unassigned
        Assert.Equal("Ctrl+Z", edited["undo"]);       // invalid override ignored
        var conflict = Assert.Single(ShortcutMap.FindConflicts(edited));
        Assert.Equal("P", conflict.Gesture);
        Assert.Equal(["hotness", "toggle_mode"], conflict.ActionIds);

        var overrides = ShortcutMap.ToOverrides(edited);
        Assert.Equal(2, overrides.Count); // hotness + redo; undo is back to default
        Assert.Equal(edited, ShortcutMap.Resolve(overrides));
    }

    // ---------- 2. Themes ----------

    // Every text and surface color found in the XAML (light design).
    private static readonly string[] TextColors =
        ["047857", "059669", "065F46", "0891B2", "0F172A", "1D4ED8", "1E293B", "1E3A8A", "1E40AF", "2563EB", "312E81", "334155", "3730A3",
         "475569", "4C1D95", "5B21B6", "64748B", "6D28D9", "7C3AED", "92400E", "94A3B8", "C2410C", "D97706", "DC2626"];

    private static readonly string[] Surfaces = ["FFFFFF", "F8FAFC", "F1F5F9", "F4F6FA", "F8FAFF", "FAFAF9"];
    private static readonly string[] Tints = ["EFF6FF", "ECFDF5", "FEF3C7", "EEF2FF", "F5F3FF", "FEF2F2", "FFF7ED"];
    private static readonly string[] FillsWithWhiteText = ["2563EB", "1D4ED8", "1E40AF", "4F46E5", "7C3AED", "DC2626", "059669", "1E293B"];

    [Fact]
    public void Themes_KeepTextReadableEverywhere()
    {
        Assert.Equal(4, ThemeCatalog.All.Count);
        Assert.Equal(["Classique clair", "Classique sombre", "Futuriste", "Rétro"], ThemeCatalog.All.Select(t => t.Name));

        foreach (var theme in ThemeCatalog.All)
        {
            foreach (var fg in TextColors)
            {
                var text = ThemeCatalog.Map(theme, fg, ColorRole.Foreground);
                foreach (var bg in Surfaces)
                {
                    double ratio = ThemeCatalog.Contrast(text, ThemeCatalog.Map(theme, bg, ColorRole.Background));
                    Assert.True(ratio >= 4.5, $"{theme.Name}: #{fg} on #{bg} = {ratio:0.00}");
                }

                foreach (var bg in Tints)
                {
                    double ratio = ThemeCatalog.Contrast(text, ThemeCatalog.Map(theme, bg, ColorRole.Background));
                    Assert.True(ratio >= 3.5, $"{theme.Name}: #{fg} on tint #{bg} = {ratio:0.00}");
                }
            }

            var white = ThemeCatalog.Map(theme, "FFFFFF", ColorRole.Foreground);
            foreach (var fill in FillsWithWhiteText)
            {
                double ratio = ThemeCatalog.Contrast(white, ThemeCatalog.Map(theme, fill, ColorRole.Background));
                Assert.True(ratio >= 3.0, $"{theme.Name}: white on #{fill} = {ratio:0.00}");
            }
        }
    }

    [Fact]
    public void Themes_MatrixCellText_PicksAReadableColorOnEveryCellShade()
    {
        // Matrix cells blend a light tint into a rich color with the combo weight; text is picked per cell.
        var pairs = new (string Tint, string Rich)[] { ("FEF3C7", "D97706"), ("D1FAE5", "059669"), ("E0E7FF", "4F46E5") };
        // Black or white ink: the better of the two always reaches 4.58:1, whatever the shade.
        var black = new Rgb(0, 0, 0);
        var white = new Rgb(255, 255, 255);
        foreach (var theme in ThemeCatalog.All)
        {
            foreach (var (tint, rich) in pairs)
            {
                for (double t = 0.0; t <= 1.0001; t += 0.05)
                {
                    var bg = ThemeCatalog.Map(theme, ThemeCatalog.Blend(Rgb.FromHex(tint), Rgb.FromHex(rich), t), ColorRole.Background);
                    var ink = ThemeCatalog.BestTextOn(bg, black, white);
                    Assert.True(ThemeCatalog.Contrast(ink, bg) >= 4.5,
                        $"{theme.Name}: cell {tint}->{rich} at {t:0.00} = {ThemeCatalog.Contrast(ink, bg):0.00}");
                }
            }
        }
    }

    [Fact]
    public void Themes_ClassicLightKeepsTheOriginalSurfaces()
    {
        var light = ThemeCatalog.Get("classic-light");
        foreach (var hex in Surfaces.Concat(Tints))
        {
            Assert.Equal(hex, ThemeCatalog.Map(light, hex, ColorRole.Background).Hex);
        }

        Assert.Equal("0F172A", ThemeCatalog.Map(light, "0F172A", ColorRole.Foreground).Hex);
        Assert.Same(light, ThemeCatalog.Get("unknown-id"));
    }
}
