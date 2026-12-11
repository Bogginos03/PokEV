using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Evaluation;

namespace PokEV.Engine.Equity;

public enum VillainThresholdUnit
{
    PercentPot = 0,
    BigBlinds = 1,
    Chips = 2
}

public enum VillainActionReaction
{
    AutoThreshold = 0,
    Fold = 1,
    Call = 2,
    Raise = 3
}

public enum HeroPositionMode
{
    FirstToAct = 0,
    AfterVillain = 1
}

public readonly record struct EvCalculationSummary(
    double PotBb,
    double EffectiveStackBb,
    double EffectiveBetBb,
    double RetainedPercent,
    double FoldPercent,
    double CallPercent,
    double RawEquityPercent,
    double EqrPercent,
    double RealizedEquityPercent,
    double RequiredCallEquityPercent,
    bool IsCallProfitable,
    double CallEvBb,
    double BetEvBb,
    double PaidByBetterPercent = 0.0,
    double RaisePercent = 0.0,
    double RawEquityVsRaisePercent = 0.0,
    double RealizedEquityVsRaisePercent = 0.0,
    double VillainRaiseTotalBb = 0.0,
    double RequiredRaiseCallEquityPercent = 0.0,
    bool ShouldCallVillainRaise = false,
    double CallRaiseEvBb = 0.0,
    EvBreakdown? Breakdown = null);

/// <summary>
/// Exact decomposition of EV(bet) in bb; the five components always sum to <see cref="TotalEvBb"/>.
/// Costs (value cut, equity denial) are negative numbers.
/// </summary>
public sealed record EvBreakdown(
    double BetBb,
    double FoldEquityBb,
    double PotEquityBb,
    double ValueBb,
    double ValueCutBb,
    double EquityDenialBb,
    double TotalEvBb,
    double CheckEvBb,
    double FoldPercent,
    double CallPercent,
    double RaisePercent,
    bool HeroCallsRaise)
{
    public double GainVsCheckBb => TotalEvBb - CheckEvBb;
}

public readonly record struct StreetPotSnapshot(
    double PotBb,
    double HeroStackBb,
    double VillainStackBb,
    double EffectiveStackBb,
    double CommittedBetBb);

public readonly record struct MultiStreetPotCascade(
    StreetPotSnapshot Flop,
    StreetPotSnapshot Turn,
    StreetPotSnapshot River);

public sealed record VillainGroupEvInput(
    string Label,
    HandStrengthBucket Bucket,
    double WeightInInput,
    double HeroRawEquityPercent,
    VillainActionReaction ManualReaction,
    double FoldThresholdValue,
    VillainThresholdUnit ThresholdUnit,
    double PaidByBetterShare = 0.0,
    bool VillainBetsFirst = false,
    double VillainFirstBetBb = 0.0,
    double BigBlindChips = 10.0,
    double RaiseFrequency = 0.0);

public sealed record BettingLineEvaluation(
    string LineLabel,
    double SizingFractionOfPot,
    double BetBb,
    double FoldPercent,
    double CallPercent,
    double HeroEquityVsCallPercent,
    double EvBb,
    double StrongAndNutsShareInCallPercent,
    bool IsBestLine,
    bool IsValueCutRisk,
    double PaidByBetterPercent = 0.0,
    bool IsOptimalValueMax = false,
    bool IsAllIn = false,
    double RaisePercent = 0.0,
    EvBreakdown? Breakdown = null);

public sealed record FacingVillainDecisionSummary(
    double VillainBetFrequencyPercent,
    double VillainCheckFrequencyPercent,
    double AverageVillainBetBb,
    double RequiredCallEquityPercent,
    double HeroRawEquityVsBetPercent,
    double HeroRealizedEquityVsBetPercent,
    double FoldEvBb,
    double CallEvBb,
    bool IsCallProfitable,
    double BestReRaiseBb,
    double BestReRaiseEvBb,
    string BestDecisionLabel,
    double PaidByBetterVsBetPercent);

public sealed record OptimalSizingResult(
    double OptimalBetBb,
    double OptimalSizingPercentPot,
    double MaxEvBb,
    double FoldPercent,
    double CallPercent,
    double HeroEquityVsCallPercent,
    double PaidByBetterPercent,
    string RecommendedLabel);

/// <summary>
/// Instant EV, pot-odds, multi-street stack cascade, Fold Equity, Paid-by-Better, and Max-EV optimizer
/// coupling Flop-E range partitions with Equit-E equity and Equity Realization (EQR).
/// </summary>
public static class EvCalculator
{
    /// <summary>
    /// Computes Call pot odds / profitability and bet/semi-bluff expected value:
    /// EV_bet = (%Fold * Pot) + (%Call * [(Eq * (Pot + Bet)) - ((1 - Eq) * Bet)]).
    /// </summary>
    public static EvCalculationSummary Compute(
        double potBb,
        double effectiveStackBb,
        double betBb,
        double retainedCombosPercent,
        double rawEquityPercent,
        double eqrPercent = 100.0,
        double paidByBetterPercent = 0.0,
        double raisePercent = 0.0,
        double rawEquityVsRaisePercent = 0.0,
        double villainRaiseMultiplier = 3.0,
        double? rawEquityVsAllPercent = null)
    {
        double pot = Math.Max(0.0, potBb);
        double stack = Math.Max(0.0, effectiveStackBb);
        double requestedBet = Math.Max(0.0, betBb);
        double effectiveBet = stack > 0.0 ? Math.Min(requestedBet, stack) : requestedBet;

        double raisePct = effectiveBet > 0.0 ? PercentageFormatter.ClampPercent(raisePercent) : 0.0;
        double totalNonFold = PercentageFormatter.ClampPercent(retainedCombosPercent);
        double callPct = PercentageFormatter.ClampPercent(Math.Max(0.0, totalNonFold - raisePct));
        double foldPct = PercentageFormatter.ClampPercent(Math.Max(0.0, 100.0 - callPct - raisePct));

        double rawEqPct = PercentageFormatter.ClampPercent(rawEquityPercent);
        double eqrPct = Math.Clamp(eqrPercent, 0.0, 200.0);
        double eqrFactor = eqrPct / 100.0;
        double eqFrac = Math.Clamp((rawEqPct / 100.0) * eqrFactor, 0.0, 1.0);
        double realizedEqPct = PercentageFormatter.ClampPercent(eqFrac * 100.0);

        double totalCallPot = pot + 2.0 * effectiveBet;
        double reqCallPct = totalCallPot > 0.0 && effectiveBet > 0.0
            ? PercentageFormatter.ClampPercent(effectiveBet / totalCallPot * 100.0)
            : 0.0;

        double evWhenCalled = (eqFrac * (pot + effectiveBet)) - ((1.0 - eqFrac) * effectiveBet);
        double callEvBb = effectiveBet > 0.0 ? evWhenCalled : pot * eqFrac;
        bool isCallProfitable = effectiveBet <= 0.0 || realizedEqPct + 1e-9 >= reqCallPct;

        double mult = Math.Max(1.0, villainRaiseMultiplier);
        double raiseTotalBb = effectiveBet > 0.0
            ? (stack > 0.0 ? Math.Min(stack, effectiveBet * mult) : effectiveBet * mult)
            : 0.0;
        double rawRaiseEqPct = PercentageFormatter.ClampPercent(rawEquityVsRaisePercent);
        double raiseEqFrac = Math.Clamp((rawRaiseEqPct / 100.0) * eqrFactor, 0.0, 1.0);
        double realizedRaiseEqPct = PercentageFormatter.ClampPercent(raiseEqFrac * 100.0);

        double toCallRaise = Math.Max(0.0, raiseTotalBb - effectiveBet);
        double raisePotTotal = pot + effectiveBet + raiseTotalBb + toCallRaise;
        double reqRaiseCallPct = toCallRaise > 0.0 && raisePotTotal > 0.0
            ? PercentageFormatter.ClampPercent(toCallRaise / raisePotTotal * 100.0)
            : 0.0;
        double evCallRaise = raiseTotalBb > 0.0
            ? (raiseEqFrac * (pot + raiseTotalBb)) - ((1.0 - raiseEqFrac) * raiseTotalBb)
            : 0.0;
        bool shouldCallRaise = raiseTotalBb > effectiveBet && evCallRaise >= -effectiveBet - 1e-9;
        double evVsRaise = effectiveBet > 0.0
            ? (toCallRaise <= 1e-9 ? evCallRaise : Math.Max(-effectiveBet, evCallRaise))
            : 0.0;

        double checkEqFrac = Math.Clamp((PercentageFormatter.ClampPercent(rawEquityVsAllPercent ?? rawEqPct) / 100.0) * eqrFactor, 0.0, 1.0);
        var breakdown = BuildBreakdown(pot, effectiveBet, foldPct, callPct, raisePct, eqFrac, raiseEqFrac, raiseTotalBb, checkEqFrac);
        double betEvBb = breakdown.TotalEvBb;
        System.Diagnostics.Debug.Assert(
            Math.Abs(betEvBb - ((foldPct / 100.0 * pot) + (callPct / 100.0 * evWhenCalled) + (raisePct / 100.0 * evVsRaise))) < 1e-6);

        return new EvCalculationSummary(
            PotBb: pot,
            EffectiveStackBb: stack,
            EffectiveBetBb: effectiveBet,
            RetainedPercent: totalNonFold,
            FoldPercent: foldPct,
            CallPercent: callPct,
            RawEquityPercent: rawEqPct,
            EqrPercent: eqrPct,
            RealizedEquityPercent: realizedEqPct,
            RequiredCallEquityPercent: reqCallPct,
            IsCallProfitable: isCallProfitable,
            CallEvBb: callEvBb,
            BetEvBb: betEvBb,
            PaidByBetterPercent: PercentageFormatter.ClampPercent(paidByBetterPercent),
            RaisePercent: raisePct,
            RawEquityVsRaisePercent: rawRaiseEqPct,
            RealizedEquityVsRaisePercent: realizedRaiseEqPct,
            VillainRaiseTotalBb: raiseTotalBb,
            RequiredRaiseCallEquityPercent: reqRaiseCallPct,
            ShouldCallVillainRaise: shouldCallRaise,
            CallRaiseEvBb: evCallRaise,
            Breakdown: breakdown);
    }

    /// <summary>
    /// Splits EV(bet) into fold equity, equity on the existing pot, value, value cut and equity denial.
    /// Percentages are 0..100, equities are realized fractions 0..1.
    /// Villain raises to <paramref name="raiseTotalBb"/>; Hero calls the raise only when that beats folding (losing the bet).
    /// </summary>
    public static EvBreakdown BuildBreakdown(
        double potBb,
        double betBb,
        double foldPercent,
        double callPercent,
        double raisePercent,
        double eqVsCallFrac,
        double eqVsRaiseFrac,
        double raiseTotalBb,
        double eqVsAllFrac)
    {
        double f = foldPercent / 100.0, c = callPercent / 100.0, r = raisePercent / 100.0;
        double evCallRaise = (eqVsRaiseFrac * (potBb + raiseTotalBb)) - ((1.0 - eqVsRaiseFrac) * raiseTotalBb);
        bool callsRaise = raiseTotalBb <= betBb + 1e-9 || evCallRaise >= -betBb;

        double foldEquity = f * potBb;
        double potEquity = (c * eqVsCallFrac + r * eqVsRaiseFrac) * potBb;
        double value = c * eqVsCallFrac * betBb + (callsRaise ? r * eqVsRaiseFrac * raiseTotalBb : 0.0);
        double valueCut = -(c * (1.0 - eqVsCallFrac) * betBb) - (callsRaise ? r * (1.0 - eqVsRaiseFrac) * raiseTotalBb : r * betBb);
        // Folding to a raise gives up the equity we had in the pot: it was counted in potEquity, so remove it here.
        double equityDenial = callsRaise ? 0.0 : -(r * eqVsRaiseFrac * potBb);

        return new EvBreakdown(
            BetBb: betBb,
            FoldEquityBb: foldEquity,
            PotEquityBb: potEquity,
            ValueBb: value,
            ValueCutBb: valueCut,
            EquityDenialBb: equityDenial,
            TotalEvBb: foldEquity + potEquity + value + valueCut + equityDenial,
            CheckEvBb: eqVsAllFrac * potBb,
            FoldPercent: foldPercent,
            CallPercent: callPercent,
            RaisePercent: raisePercent,
            HeroCallsRaise: callsRaise);
    }

    /// <summary>
    /// Computes cascading Pot, Hero stack, Villain stack and Effective stack across Flop -> Turn -> River.
    /// Each street's called bet reduces remaining stacks and increases the next street's pot by 2 * bet.
    /// </summary>
    public static MultiStreetPotCascade ComputeMultiStreetStates(
        double flopPotBb,
        double heroFlopStackBb,
        double villainFlopStackBb,
        double flopBetBb,
        double turnBetBb,
        double riverBetBb)
    {
        double fPot = Math.Max(0.0, flopPotBb);
        double fHero = Math.Max(0.0, heroFlopStackBb);
        double fVillain = Math.Max(0.0, villainFlopStackBb);
        double fEff = Math.Min(fHero, fVillain);
        double fBet = Math.Clamp(Math.Max(0.0, flopBetBb), 0.0, fEff);

        double tPot = fPot + (2.0 * fBet);
        double tHero = Math.Max(0.0, fHero - fBet);
        double tVillain = Math.Max(0.0, fVillain - fBet);
        double tEff = Math.Min(tHero, tVillain);
        double tBet = Math.Clamp(Math.Max(0.0, turnBetBb), 0.0, tEff);

        double rPot = tPot + (2.0 * tBet);
        double rHero = Math.Max(0.0, tHero - tBet);
        double rVillain = Math.Max(0.0, tVillain - tBet);
        double rEff = Math.Min(rHero, rVillain);
        double rBet = Math.Clamp(Math.Max(0.0, riverBetBb), 0.0, rEff);

        return new MultiStreetPotCascade(
            Flop: new StreetPotSnapshot(fPot, fHero, fVillain, fEff, fBet),
            Turn: new StreetPotSnapshot(tPot, tHero, tVillain, tEff, tBet),
            River: new StreetPotSnapshot(rPot, rHero, rVillain, rEff, rBet));
    }

    public static double ChipsToBb(double chips, double bigBlindChips) =>
        chips / Math.Max(0.01, bigBlindChips);

    public static double BbToChips(double bb, double bigBlindChips) =>
        bb * Math.Max(0.01, bigBlindChips);

    /// <summary>
    /// Converts a threshold value cleanly between % Pot, Big Blinds, and Chips. Values &lt;= 0 or +Infinity denote infinity (never fold).
    /// </summary>
    public static double ConvertThresholdValue(
        double value,
        VillainThresholdUnit fromUnit,
        VillainThresholdUnit toUnit,
        double potBb,
        double bigBlindChips = 10.0)
    {
        if (value <= 0.0 || double.IsInfinity(value) || double.IsNaN(value))
        {
            return 0.0;
        }

        if (fromUnit == toUnit)
        {
            return value;
        }

        double safePot = Math.Max(0.01, potBb);
        double safeBb = Math.Max(0.01, bigBlindChips);
        double asBb = fromUnit switch
        {
            VillainThresholdUnit.PercentPot => (value / 100.0) * safePot,
            VillainThresholdUnit.Chips => value / safeBb,
            _ => value
        };

        return toUnit switch
        {
            VillainThresholdUnit.PercentPot => (asBb / safePot) * 100.0,
            VillainThresholdUnit.Chips => asBb * safeBb,
            _ => asBb
        };
    }

    /// <summary>
    /// Determines whether a Villain group Folds, Calls, or Raises facing a specific bet size
    /// given manual override or custom % Pot / bb / Chips fold threshold.
    /// Threshold &lt;= 0 or +Infinity means Villain NEVER folds on any bet size.
    /// </summary>
    public static VillainActionReaction ResolveReactionForBet(
        double betBb,
        double potBb,
        VillainActionReaction manualReaction,
        double foldThresholdValue,
        VillainThresholdUnit unit,
        double bigBlindChips = 10.0)
    {
        if (manualReaction != VillainActionReaction.AutoThreshold)
        {
            return manualReaction;
        }

        if (betBb <= 0.0 ||
            foldThresholdValue <= 0.0 ||
            double.IsInfinity(foldThresholdValue) ||
            double.IsNaN(foldThresholdValue))
        {
            return VillainActionReaction.Call;
        }

        double triggerBb = ThresholdToBb(foldThresholdValue, unit, potBb, bigBlindChips);

        return betBb + 1e-9 >= triggerBb
            ? VillainActionReaction.Fold
            : VillainActionReaction.Call;
    }

    private static double ThresholdToBb(double value, VillainThresholdUnit unit, double potBb, double bigBlindChips) =>
        unit switch
        {
            VillainThresholdUnit.PercentPot => Math.Max(0.0, potBb) * (value / 100.0),
            VillainThresholdUnit.Chips => value / Math.Max(0.01, bigBlindChips),
            _ => value
        };

    /// <summary>
    /// Computes the weighted proportion of Villain's group combos that strictly beat Hero's hand
    /// on the current board (exact 5..7 card evaluation when board &gt;= 3).
    /// </summary>
    public static double ComputePaidByBetterShare(
        HandRange heroRange,
        HandRange villainGroupRange,
        ReadOnlySpan<Card> board)
    {
        if (heroRange.IsEmpty || villainGroupRange.IsEmpty)
        {
            return 0.0;
        }

        if (board.Length < 3)
        {
            return 0.0;
        }

        CardMask boardMask = CardMask.FromCards(board);
        var heroCombos = heroRange.CombosSpan;
        var villainCombos = villainGroupRange.CombosSpan;

        // Avoid quadratic blowup on ultra-wide range vs range; subsample hero uniformly when huge
        int heroStep = heroCombos.Length * villainCombos.Length > 150_000
            ? Math.Max(1, heroCombos.Length / 100)
            : 1;

        double totalPairWeight = 0.0;
        double betterVillainWeight = 0.0;

        for (int h = 0; h < heroCombos.Length; h += heroStep)
        {
            var hc = heroCombos[h];
            if (hc.Weight <= 0.0 || hc.Combo.Mask.Overlaps(boardMask))
            {
                continue;
            }

            var heroEval = HandEvaluator.Evaluate(hc.Combo.Mask | boardMask);

            for (int v = 0; v < villainCombos.Length; v++)
            {
                var vc = villainCombos[v];
                if (vc.Weight <= 0.0 ||
                    vc.Combo.Mask.Overlaps(boardMask) ||
                    vc.Combo.Mask.Overlaps(hc.Combo.Mask))
                {
                    continue;
                }

                double pairW = hc.Weight * vc.Weight;
                totalPairWeight += pairW;

                var vEval = HandEvaluator.Evaluate(vc.Combo.Mask | boardMask);
                if (vEval.Score > heroEval.Score)
                {
                    betterVillainWeight += pairW;
                }
            }
        }

        return totalPairWeight > 0.0 ? Math.Clamp(betterVillainWeight / totalPairWeight, 0.0, 1.0) : 0.0;
    }

    /// <summary>
    /// Evaluates the Value-Max optimal line first, followed by Check, 33% Pot, 75% Pot, All-In
    /// (and an optional explicit custom sizing if supplied).
    /// </summary>
    public static IReadOnlyList<BettingLineEvaluation> CompareLines(
        double potBb,
        double effectiveStackBb,
        double eqrPercent,
        IReadOnlyList<VillainGroupEvInput> groups,
        double? customBetBb = null,
        double villainRaiseMultiplier = 3.0)
    {
        double pot = Math.Max(0.0, potBb);
        double stack = Math.Max(0.0, effectiveStackBb);

        var optimal = OptimizeMaxEvSizing(pot, stack, eqrPercent, groups, villainRaiseMultiplier);
        double optFrac = pot > 0.0 && optimal.OptimalBetBb > 0.0 ? optimal.OptimalBetBb / pot : 0.0;
        bool optIsAllIn = stack > 0.0 && optimal.OptimalBetBb > 0.0 && Math.Abs(optimal.OptimalBetBb - stack) <= 0.01;
        var optimalLine = (optimal.OptimalBetBb <= 0.0
            ? EvaluateForBet("Max EV · Check", 0.0, 0.0, pot, stack, eqrPercent, groups, villainRaiseMultiplier)
            : EvaluateForBet($"Max EV · {optimal.OptimalSizingPercentPot:0.#} %", optFrac, optimal.OptimalBetBb, pot, stack, eqrPercent, groups, villainRaiseMultiplier))
            with { IsOptimalValueMax = true, IsAllIn = optIsAllIn };

        double allInBb = stack > 0.0 ? stack : Math.Max(pot * 2.0, 20.0);
        double allInFrac = pot > 0.0 ? allInBb / pot : 0.0;
        var allInLine = EvaluateForBet("All-In", allInFrac, allInBb, pot, stack, eqrPercent, groups, villainRaiseMultiplier)
            with { IsAllIn = true };

        var lines = new List<BettingLineEvaluation>
        {
            optimalLine,
            EvaluateForBet("Check", 0.0, 0.0, pot, stack, eqrPercent, groups, villainRaiseMultiplier),
            EvaluateForBet("Bet 33 %", 0.33, pot * 0.33, pot, stack, eqrPercent, groups, villainRaiseMultiplier),
            EvaluateForBet("Bet 75 %", 0.75, pot * 0.75, pot, stack, eqrPercent, groups, villainRaiseMultiplier),
            allInLine
        };

        if (customBetBb is double cb && cb > 0.0 &&
            lines.Skip(1).All(l => Math.Abs(l.BetBb - cb) > 0.05))
        {
            double frac = pot > 0.0 ? cb / pot : 0.0;
            lines.Add(EvaluateForBet($"Test · {cb:0.##} bb", frac, cb, pot, stack, eqrPercent, groups, villainRaiseMultiplier));
        }

        int bestIdx = 0;
        for (int i = 1; i < lines.Count; i++)
        {
            if (lines[i].EvBb > lines[bestIdx].EvBb + 1e-6)
            {
                bestIdx = i;
            }
        }

        lines[bestIdx] = lines[bestIdx] with { IsBestLine = true };
        return lines;
    }

    /// <summary>
    /// Evaluates a single custom bet size in bb for interactive what-if comparison.
    /// </summary>
    public static BettingLineEvaluation EvaluateCustomSizing(
        double potBb,
        double effectiveStackBb,
        double eqrPercent,
        IReadOnlyList<VillainGroupEvInput> groups,
        double betBb,
        string label = "Test",
        double villainRaiseMultiplier = 3.0)
    {
        double pot = Math.Max(0.0, potBb);
        double stack = Math.Max(0.0, effectiveStackBb);
        double bet = Math.Max(0.0, betBb);
        double frac = pot > 0.0 ? bet / pot : 0.0;
        return EvaluateForBet(label, frac, bet, pot, stack, eqrPercent, groups, villainRaiseMultiplier);
    }

    /// <summary>
    /// Evaluates Hero's decision when Villain acts first (AfterVillain mode):
    /// computes Fold (0 bb), Call vs Villain's betting groups, and optimal Re-Raise lines.
    /// </summary>
    public static FacingVillainDecisionSummary AnalyzeFacingVillainAction(
        double potBb,
        double effectiveStackBb,
        double eqrPercent,
        IReadOnlyList<VillainGroupEvInput> groups,
        out IReadOnlyList<BettingLineEvaluation> decisionLines)
    {
        double pot = Math.Max(0.0, potBb);
        double stack = Math.Max(0.0, effectiveStackBb);
        double totalWeight = groups.Sum(g => Math.Max(0.0, g.WeightInInput));
        double eqrFactor = Math.Clamp(eqrPercent / 100.0, 0.0, 2.0);

        var bettingGroups = groups.Where(g => g.VillainBetsFirst && g.WeightInInput > 0.0).ToList();
        double betW = bettingGroups.Sum(g => g.WeightInInput);
        double checkW = Math.Max(0.0, totalWeight - betW);
        double betFreqPct = totalWeight > 0.0 ? PercentageFormatter.ClampPercent(betW / totalWeight * 100.0) : 0.0;
        double checkFreqPct = PercentageFormatter.ClampPercent(100.0 - betFreqPct);

        if (betW <= 0.0)
        {
            var checkLines = CompareLines(pot, stack, eqrPercent, groups);
            decisionLines = checkLines;
            var bestCheckLine = checkLines.First(l => l.IsBestLine);
            double rawAll = totalWeight > 0.0 ? groups.Sum(g => g.WeightInInput * g.HeroRawEquityPercent) / totalWeight : 50.0;
            double realAll = PercentageFormatter.ClampPercent(rawAll * eqrFactor);
            return new FacingVillainDecisionSummary(
                VillainBetFrequencyPercent: 0.0,
                VillainCheckFrequencyPercent: 100.0,
                AverageVillainBetBb: 0.0,
                RequiredCallEquityPercent: 0.0,
                HeroRawEquityVsBetPercent: rawAll,
                HeroRealizedEquityVsBetPercent: realAll,
                FoldEvBb: 0.0,
                CallEvBb: bestCheckLine.EvBb,
                IsCallProfitable: true,
                BestReRaiseBb: bestCheckLine.BetBb,
                BestReRaiseEvBb: bestCheckLine.EvBb,
                BestDecisionLabel: bestCheckLine.LineLabel,
                PaidByBetterVsBetPercent: bestCheckLine.PaidByBetterPercent);
        }

        double rawVBet = bettingGroups.Sum(g => g.WeightInInput * Math.Max(0.0, g.VillainFirstBetBb)) / betW;
        double vBet = stack > 0.0 ? Math.Min(stack, rawVBet) : rawVBet;
        double heroRawEqVsBet = PercentageFormatter.ClampPercent(bettingGroups.Sum(g => g.WeightInInput * g.HeroRawEquityPercent) / betW);
        double heroRealEqFrac = Math.Clamp((heroRawEqVsBet / 100.0) * eqrFactor, 0.0, 1.0);
        double heroRealEqPct = PercentageFormatter.ClampPercent(heroRealEqFrac * 100.0);
        double paidBetterVsBet = PercentageFormatter.ClampPercent(
            bettingGroups.Sum(g => g.WeightInInput * Math.Clamp(g.PaidByBetterShare, 0.0, 1.0)) / betW * 100.0);

        double callTotalPot = pot + (2.0 * vBet);
        double reqCallEqPct = vBet > 0.0 && callTotalPot > 0.0
            ? PercentageFormatter.ClampPercent(vBet / callTotalPot * 100.0)
            : 0.0;
        double callEvBb = (heroRealEqFrac * (pot + vBet)) - ((1.0 - heroRealEqFrac) * vBet);
        bool isCallProf = vBet <= 0.0 || heroRealEqPct + 1e-9 >= reqCallEqPct;

        var candidates = new SortedSet<double>();
        if (stack > vBet + 0.01) candidates.Add(Math.Round(stack, 3));
        foreach (double mult in new[] { 2.0, 2.25, 2.5, 3.0, 3.5, 4.0, 5.0 })
        {
            double r = vBet * mult;
            if (r > vBet + 0.01 && (stack <= 0.0 || r <= stack))
            {
                candidates.Add(Math.Round(r, 3));
            }
        }
        double minRaise = vBet * 2.0;
        double potAfterCall = pot + vBet;
        foreach (var g in bettingGroups)
        {
            if (g.FoldThresholdValue <= 0.0 || double.IsInfinity(g.FoldThresholdValue)) continue;
            double trig = ThresholdToBb(g.FoldThresholdValue, g.ThresholdUnit, potAfterCall, g.BigBlindChips);
            if (trig >= minRaise && (stack <= 0.0 || trig <= stack))
            {
                candidates.Add(Math.Round(trig, 3));
            }
        }

        BettingLineEvaluation foldLine = new("Fold", 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, false, false, 0.0);
        BettingLineEvaluation callLine = new("Call", pot > 0 ? vBet / pot : 0.0, vBet, 0.0, 100.0, heroRealEqPct, callEvBb, 0.0, false, false, paidBetterVsBet);

        BettingLineEvaluation bestReRaise = foldLine;
        double bestReRaiseEv = double.NegativeInfinity;
        foreach (double r in candidates)
        {
            var eval = EvaluateHeroReRaise(pot, vBet, stack, eqrPercent, bettingGroups, r, $"Raise {r:0.##} bb");
            if (eval.EvBb > bestReRaiseEv)
            {
                bestReRaiseEv = eval.EvBb;
                bestReRaise = eval;
            }
        }

        double maxOverallEv = Math.Max(0.0, Math.Max(callEvBb, bestReRaiseEv));
        BettingLineEvaluation optimalRow;
        if (maxOverallEv <= 1e-6)
        {
            optimalRow = foldLine with { LineLabel = "Max EV · Fold", IsOptimalValueMax = true, IsBestLine = true };
        }
        else if (callEvBb >= bestReRaiseEv - 1e-6)
        {
            optimalRow = callLine with { LineLabel = "Max EV · Call", IsOptimalValueMax = true, IsBestLine = true };
        }
        else
        {
            optimalRow = bestReRaise with
            {
                LineLabel = $"Max EV · Raise {bestReRaise.BetBb:0.##} bb",
                IsOptimalValueMax = true,
                IsBestLine = true,
                IsAllIn = stack > 0.0 && Math.Abs(bestReRaise.BetBb - stack) <= 0.01
            };
        }

        double r25 = vBet > 0 ? (stack > 0 ? Math.Min(stack, vBet * 2.5) : vBet * 2.5) : pot * 0.5;
        double r30 = vBet > 0 ? (stack > 0 ? Math.Min(stack, vBet * 3.0) : vBet * 3.0) : pot * 0.75;
        double allIn = stack > 0.0 ? stack : Math.Max(vBet * 4.0, pot * 2.0);

        decisionLines =
        [
            optimalRow,
            foldLine,
            callLine,
            EvaluateHeroReRaise(pot, vBet, stack, eqrPercent, bettingGroups, r25, $"Raise ×2.5 · {r25:0.##} bb"),
            EvaluateHeroReRaise(pot, vBet, stack, eqrPercent, bettingGroups, r30, $"Raise ×3 · {r30:0.##} bb"),
            EvaluateHeroReRaise(pot, vBet, stack, eqrPercent, bettingGroups, allIn, "All-In") with { IsAllIn = true }
        ];

        string recLabel = optimalRow.LineLabel.Replace("Max EV · ", string.Empty, StringComparison.Ordinal);
        return new FacingVillainDecisionSummary(
            VillainBetFrequencyPercent: betFreqPct,
            VillainCheckFrequencyPercent: checkFreqPct,
            AverageVillainBetBb: vBet,
            RequiredCallEquityPercent: reqCallEqPct,
            HeroRawEquityVsBetPercent: heroRawEqVsBet,
            HeroRealizedEquityVsBetPercent: heroRealEqPct,
            FoldEvBb: 0.0,
            CallEvBb: callEvBb,
            IsCallProfitable: isCallProf,
            BestReRaiseBb: bestReRaise.BetBb,
            BestReRaiseEvBb: bestReRaiseEv,
            BestDecisionLabel: recLabel,
            PaidByBetterVsBetPercent: paidBetterVsBet);
    }

    public static BettingLineEvaluation EvaluateHeroReRaise(
        double potBb,
        double villainBetBb,
        double stackBb,
        double eqrPercent,
        IReadOnlyList<VillainGroupEvInput> bettingGroups,
        double raiseTotalBb,
        string label)
    {
        double pot = Math.Max(0.0, potBb);
        double vBet = Math.Max(0.0, villainBetBb);
        double stack = Math.Max(0.0, stackBb);
        double totalBet = stack > 0.0 ? Math.Min(stack, Math.Max(vBet, raiseTotalBb)) : Math.Max(vBet, raiseTotalBb);

        double totalW = bettingGroups.Sum(g => Math.Max(0.0, g.WeightInInput));
        if (totalW <= 0.0)
        {
            return new BettingLineEvaluation(label, pot > 0 ? totalBet / pot : 0.0, totalBet, 0, 100, 50, 0, 0, false, false, 0);
        }

        double eqrFactor = Math.Clamp(eqrPercent / 100.0, 0.0, 2.0);
        double potWithVillainBet = pot + vBet;
        double extraBet = Math.Max(0.0, totalBet - vBet);

        double foldW = 0.0;
        double callW = 0.0;
        double callEqWeighted = 0.0;
        double strongNutsCallW = 0.0;
        double paidBetterCallW = 0.0;
        bool hasExplicitPaid = false;

        foreach (var g in bettingGroups)
        {
            double w = Math.Max(0.0, g.WeightInInput);
            if (w <= 0.0) continue;

            var reaction = g.ManualReaction == VillainActionReaction.Fold
                ? VillainActionReaction.Fold
                : (g.ManualReaction == VillainActionReaction.Call
                    ? VillainActionReaction.Call
                    : ResolveReactionForBet(extraBet > 0 ? totalBet : 0.0, potWithVillainBet, VillainActionReaction.AutoThreshold, g.FoldThresholdValue, g.ThresholdUnit, g.BigBlindChips));

            if (reaction == VillainActionReaction.Fold)
            {
                foldW += w;
            }
            else
            {
                callW += w;
                callEqWeighted += w * g.HeroRawEquityPercent;
                if (g.PaidByBetterShare > 0.0) hasExplicitPaid = true;
                paidBetterCallW += w * Math.Clamp(g.PaidByBetterShare, 0.0, 1.0);
                if (g.Bucket is HandStrengthBucket.Nuts or HandStrengthBucket.StrongHand)
                {
                    strongNutsCallW += w;
                }
            }
        }

        double foldPct = PercentageFormatter.ClampPercent(foldW / totalW * 100.0);
        double callPct = PercentageFormatter.ClampPercent(callW / totalW * 100.0);
        double rawEqVsCall = callW > 0.0 ? PercentageFormatter.ClampPercent(callEqWeighted / callW) : 0.0;
        double realEqFrac = Math.Clamp((rawEqVsCall / 100.0) * eqrFactor, 0.0, 1.0);
        double realEqPct = PercentageFormatter.ClampPercent(realEqFrac * 100.0);
        double paidBetterPct = callW > 0.0
            ? PercentageFormatter.ClampPercent((hasExplicitPaid ? paidBetterCallW : strongNutsCallW) / callW * 100.0)
            : 0.0;

        double evWhenCalled = (realEqFrac * (pot + totalBet)) - ((1.0 - realEqFrac) * totalBet);
        double evBb = (foldPct / 100.0 * potWithVillainBet) + (callPct / 100.0 * evWhenCalled);

        double strongSharePct = callW > 0.0 ? PercentageFormatter.ClampPercent(strongNutsCallW / callW * 100.0) : 0.0;
        bool valueCut = callW > 0.0 && ((paidBetterPct >= 50.0 && realEqPct < 50.0) || (strongSharePct >= 50.0 && realEqPct < 45.0));

        return new BettingLineEvaluation(
            label,
            pot > 0.0 ? totalBet / pot : 0.0,
            totalBet,
            foldPct,
            callPct,
            realEqPct,
            evBb,
            strongSharePct,
            IsBestLine: false,
            IsValueCutRisk: valueCut,
            PaidByBetterPercent: paidBetterPct);
    }

    /// <summary>
    /// Solves the piecewise-linear EV(bet) optimization problem over [0 .. effectiveStackBb]
    /// using threshold breakpoints, stack boundaries, and dense % Pot candidates to find the true Max-EV sizing.
    /// </summary>
    public static OptimalSizingResult OptimizeMaxEvSizing(
        double potBb,
        double effectiveStackBb,
        double eqrPercent,
        IReadOnlyList<VillainGroupEvInput> groups,
        double villainRaiseMultiplier = 3.0)
    {
        double pot = Math.Max(0.0, potBb);
        double maxBet = effectiveStackBb > 0.0 ? effectiveStackBb : Math.Max(pot * 2.0, 20.0);

        var candidates = new SortedSet<double> { 0.0, maxBet };

        // Standard grid steps: 10%..200% pot every 5%, plus micro bet 0.1*pot
        if (pot > 0.0)
        {
            for (int pct = 10; pct <= 200; pct += 5)
            {
                double b = pot * (pct / 100.0);
                if (b <= maxBet) candidates.Add(Math.Round(b, 3));
            }

            foreach (double specialPct in new[] { 25.0, 33.0, 66.0, 75.0, 125.0, 150.0 })
            {
                double b = pot * (specialPct / 100.0);
                if (b <= maxBet) candidates.Add(Math.Round(b, 3));
            }
        }

        // Exact piecewise discontinuity breakpoints from every group's fold threshold:
        // just below (extract maximum value before Villain folds) and exact threshold (gain fold equity cleanly)
        foreach (var g in groups)
        {
            if (g.ManualReaction != VillainActionReaction.AutoThreshold) continue;
            if (g.FoldThresholdValue <= 0.0 || double.IsInfinity(g.FoldThresholdValue) || double.IsNaN(g.FoldThresholdValue)) continue;

            double triggerBb = ThresholdToBb(g.FoldThresholdValue, g.ThresholdUnit, pot, g.BigBlindChips);

            if (triggerBb > 0.05 && triggerBb <= maxBet)
            {
                candidates.Add(Math.Round(triggerBb, 3));
                double justBelow = Math.Max(0.05, triggerBb - 0.05);
                if (justBelow <= maxBet)
                {
                    candidates.Add(Math.Round(justBelow, 3));
                }
            }
        }

        BettingLineEvaluation bestEval = EvaluateForBet("Check", 0.0, 0.0, pot, maxBet, eqrPercent, groups, villainRaiseMultiplier);
        foreach (double candBet in candidates)
        {
            if (candBet <= 0.0) continue;
            double frac = pot > 0.0 ? candBet / pot : 0.0;
            var eval = EvaluateForBet("Opt", frac, candBet, pot, maxBet, eqrPercent, groups, villainRaiseMultiplier);
            if (eval.EvBb > bestEval.EvBb + 1e-6)
            {
                bestEval = eval;
            }
        }

        double optPct = pot > 0.0 ? bestEval.BetBb / pot * 100.0 : 0.0;
        string recLabel = bestEval.BetBb <= 0.0
            ? $"Check · {FormatSigned(bestEval.EvBb)}"
            : $"Bet {optPct:0.#} % Pot · {bestEval.BetBb:0.##} bb · {FormatSigned(bestEval.EvBb)}";

        return new OptimalSizingResult(
            OptimalBetBb: bestEval.BetBb,
            OptimalSizingPercentPot: optPct,
            MaxEvBb: bestEval.EvBb,
            FoldPercent: bestEval.FoldPercent,
            CallPercent: bestEval.CallPercent,
            HeroEquityVsCallPercent: bestEval.HeroEquityVsCallPercent,
            PaidByBetterPercent: bestEval.PaidByBetterPercent,
            RecommendedLabel: recLabel);
    }

    private static BettingLineEvaluation EvaluateForBet(
        string label,
        double sizingFrac,
        double rawBetBb,
        double pot,
        double stack,
        double eqrPercent,
        IReadOnlyList<VillainGroupEvInput> groups,
        double villainRaiseMultiplier = 3.0)
    {
        double bet = sizingFrac <= 0.0 && rawBetBb <= 0.0
            ? 0.0
            : (stack > 0.0 ? Math.Min(rawBetBb, stack) : rawBetBb);

        double totalWeight = groups.Sum(g => Math.Max(0.0, g.WeightInInput));
        double eqrFactor = Math.Clamp(eqrPercent / 100.0, 0.0, 2.0);

        if (totalWeight <= 0.0)
        {
            return new BettingLineEvaluation(label, sizingFrac, bet, 0, 100, 50, 0, 0, false, false, 0);
        }

        if (bet <= 0.0)
        {
            double rawAllEq = groups.Sum(g => Math.Max(0.0, g.WeightInInput) * g.HeroRawEquityPercent) / totalWeight;
            double allPaidBetter = groups.Sum(g => Math.Max(0.0, g.WeightInInput) * Math.Clamp(g.PaidByBetterShare, 0.0, 1.0)) / totalWeight;
            double realizedAllFrac = Math.Clamp((rawAllEq / 100.0) * eqrFactor, 0.0, 1.0);
            double checkEv = realizedAllFrac * pot;
            return new BettingLineEvaluation(
                label,
                0.0,
                0.0,
                FoldPercent: 0.0,
                CallPercent: 100.0,
                HeroEquityVsCallPercent: PercentageFormatter.ClampPercent(realizedAllFrac * 100.0),
                EvBb: checkEv,
                StrongAndNutsShareInCallPercent: 0.0,
                IsBestLine: false,
                IsValueCutRisk: false,
                PaidByBetterPercent: PercentageFormatter.ClampPercent(allPaidBetter * 100.0),
                Breakdown: BuildBreakdown(pot, 0.0, 0.0, 100.0, 0.0, realizedAllFrac, 0.0, 0.0, realizedAllFrac));
        }

        double foldW = 0.0;
        double callW = 0.0;
        double raiseW = 0.0;
        double callEqWeightedSum = 0.0;
        double raiseEqWeightedSum = 0.0;
        double strongNutsNonFoldW = 0.0;
        double paidBetterCallW = 0.0;
        double paidBetterRaiseW = 0.0;
        bool hasExplicitPaidByBetter = false;

        foreach (var g in groups)
        {
            double w = Math.Max(0.0, g.WeightInInput);
            if (w <= 0.0) continue;

            var reaction = ResolveReactionForBet(bet, pot, g.ManualReaction, g.FoldThresholdValue, g.ThresholdUnit, g.BigBlindChips);
            if (reaction == VillainActionReaction.Fold)
            {
                foldW += w;
                continue;
            }

            // Auto mode: a continuing group mixes calls and raises; a manual reaction is pure.
            double groupRaiseW = reaction == VillainActionReaction.Raise
                ? w
                : (g.ManualReaction == VillainActionReaction.AutoThreshold ? w * Math.Clamp(g.RaiseFrequency, 0.0, 1.0) : 0.0);
            double groupCallW = w - groupRaiseW;
            double paid = Math.Clamp(g.PaidByBetterShare, 0.0, 1.0);
            if (g.PaidByBetterShare > 0.0) hasExplicitPaidByBetter = true;
            if (g.Bucket is HandStrengthBucket.Nuts or HandStrengthBucket.StrongHand)
            {
                strongNutsNonFoldW += w;
            }

            raiseW += groupRaiseW;
            raiseEqWeightedSum += groupRaiseW * g.HeroRawEquityPercent;
            paidBetterRaiseW += groupRaiseW * paid;
            callW += groupCallW;
            callEqWeightedSum += groupCallW * g.HeroRawEquityPercent;
            paidBetterCallW += groupCallW * paid;
        }

        double foldPct = PercentageFormatter.ClampPercent(foldW / totalWeight * 100.0);
        double callPct = PercentageFormatter.ClampPercent(callW / totalWeight * 100.0);
        double raisePct = PercentageFormatter.ClampPercent(raiseW / totalWeight * 100.0);
        double continueW = callW + raiseW;

        double rawEqVsCallPct = callW > 0.0
            ? PercentageFormatter.ClampPercent(callEqWeightedSum / callW)
            : (raiseW > 0.0 ? PercentageFormatter.ClampPercent(raiseEqWeightedSum / raiseW) : 0.0);
        double realizedEqVsCallFrac = Math.Clamp((rawEqVsCallPct / 100.0) * eqrFactor, 0.0, 1.0);
        double realizedEqVsCallPct = PercentageFormatter.ClampPercent(realizedEqVsCallFrac * 100.0);

        double rawEqVsRaisePct = raiseW > 0.0 ? PercentageFormatter.ClampPercent(raiseEqWeightedSum / raiseW) : 0.0;
        double realizedEqVsRaiseFrac = Math.Clamp((rawEqVsRaisePct / 100.0) * eqrFactor, 0.0, 1.0);

        double paidBetterPct = continueW > 0.0
            ? PercentageFormatter.ClampPercent((hasExplicitPaidByBetter ? (paidBetterCallW + paidBetterRaiseW) : strongNutsNonFoldW) / continueW * 100.0)
            : 0.0;

        double mult = Math.Max(1.0, villainRaiseMultiplier);
        double raiseTotal = stack > 0.0 ? Math.Min(stack, bet * mult) : bet * mult;
        double eqAllFrac = Math.Clamp(
            (groups.Sum(g => Math.Max(0.0, g.WeightInInput) * g.HeroRawEquityPercent) / totalWeight / 100.0) * eqrFactor, 0.0, 1.0);
        var breakdown = BuildBreakdown(pot, bet, foldPct, callPct, raisePct, realizedEqVsCallFrac, realizedEqVsRaiseFrac, raiseTotal, eqAllFrac);
        double evBb = breakdown.TotalEvBb;

        double strongSharePct = continueW > 0.0 ? PercentageFormatter.ClampPercent(strongNutsNonFoldW / continueW * 100.0) : 0.0;
        bool valueCut = continueW > 0.0 && ((paidBetterPct >= 50.0 && realizedEqVsCallPct < 50.0) || (strongSharePct >= 50.0 && realizedEqVsCallPct < 45.0));

        return new BettingLineEvaluation(
            label,
            sizingFrac,
            bet,
            foldPct,
            callPct,
            realizedEqVsCallPct,
            evBb,
            strongSharePct,
            IsBestLine: false,
            IsValueCutRisk: valueCut,
            PaidByBetterPercent: paidBetterPct,
            RaisePercent: raisePct,
            Breakdown: breakdown);
    }

    private static string FormatSigned(double bb) =>
        bb >= 0.0
            ? $"+{bb.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} bb"
            : $"{bb.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} bb";
}
