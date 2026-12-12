using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Equity;
using PokEV.Engine.Ranges;

namespace PokEV.Engine.Evaluation;

public enum TrainingMode
{
    Equity = 0,
    RangeHitRate = 1
}

public enum EquityQuestionScope
{
    Mixed = 0,
    PreflopOnly = 1,
    FlopOnly = 2
}

public readonly record struct TrainingScoreBreakdown(
    double AbsoluteErrorPercent,
    double PointsAdded);

public sealed record TrainingQuestion(
    TrainingMode Mode,
    bool IsPreflopSpot,
    string SpotTitle,
    string SpotSubtitle,
    string HeroPosition,
    string HeroRangeName,
    HandRange HeroRange,
    string VillainPosition,
    string VillainRangeName,
    HandRange VillainRange,
    HandRange PostflopHitRange,
    Card[] FlopCards,
    Combo? HeroHand,
    string QuestionPrompt,
    double ActualPercent,
    string ExplanationText);

/// <summary>
/// Generates realistic 10-question Training spots reusing Equit-E JSON ranges
/// and Flop-E postflop / equity engines.
/// Game 1 tests pure Preflop &amp; Flop equity (no pot odds or Call/Fold bias).
/// Game 2 tests Flop-E preflop-range hit-rate reading.
/// </summary>
public sealed class TrainingQuizService
{
    private sealed record MatchupSpotTemplate(
        GameFormat Format,
        int StackBb,
        string FormatLabel,
        string HeroPos,
        AutoPlayerRole HeroRole,
        string HeroAction,
        string HeroRangeTitle,
        string VillainPos,
        AutoPlayerRole VillainRole,
        string VillainAction,
        string VillainRangeTitle,
        string SpotTitle,
        string? HeroRangeText = null,
        string? VillainRangeText = null);

    /// <summary>Spot built from two <see cref="PresetRanges"/> GTO / short-stack references instead of the auto-range library.</summary>
    private static MatchupSpotTemplate Gto(GameFormat format, int stackBb, string formatLabel, string heroPos, string heroPresetId, string villainPos, string villainPresetId, string title)
    {
        var hero = PresetRanges.Get(heroPresetId);
        var villain = PresetRanges.Get(villainPresetId);
        return new(format, stackBb, formatLabel, heroPos, AutoPlayerRole.Opener, string.Empty, hero.Name, villainPos, AutoPlayerRole.Defender, string.Empty, villain.Name, title, hero.RangeText, villain.RangeText);
    }

    private sealed record HitRateProfileTemplate(
        GameFormat Format,
        int StackBb,
        string FormatLabel,
        string Position,
        AutoPlayerRole Role,
        string Action,
        string Label);

    private static readonly MatchupSpotTemplate[] Mode1Spots =
    [
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "BTN", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · BTN", "BB", AutoPlayerRole.Defender, "Defend BB", "Défense BB · BB", "BTN vs BB · Pot relancé"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "CO", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · CO", "BB", AutoPlayerRole.Defender, "Defend BB", "Défense BB · BB", "CO vs BB · Pot relancé"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "CO", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · CO", "BTN", AutoPlayerRole.Defender, "Call Open", "Call Open · BTN", "CO vs BTN · Position"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "HJ", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · HJ", "BB", AutoPlayerRole.Defender, "Defend BB", "Défense BB · BB", "HJ vs BB · Pot relancé"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "SB", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · SB", "BB", AutoPlayerRole.Defender, "Defend BB", "Défense BB · BB", "SB vs BB · Blind War"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "UTG", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · UTG", "BTN", AutoPlayerRole.Defender, "Call Open", "Call Open · BTN", "UTG vs BTN · Pot relancé"),
        new(GameFormat.Mtt, 50, "MTT 50bb", "BTN", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · BTN", "BB", AutoPlayerRole.Defender, "Defend BB", "Défense BB · BB", "MTT 50bb · BTN vs BB"),
        new(GameFormat.Mtt, 25, "MTT 25bb", "CO", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · CO", "BB", AutoPlayerRole.Defender, "Defend BB", "Défense BB · BB", "MTT 25bb · CO vs BB"),
        new(GameFormat.Expresso, 25, "Expresso 25bb", "BTN", AutoPlayerRole.Opener, "Open Raise Standard", "Open Raise Standard · BTN", "BB", AutoPlayerRole.Defender, "Defend BB", "Défense BB · BB", "Expresso 25bb · BTN vs BB"),

        // GTO references (PresetRanges): both sides of each spot, so Hero is sometimes the caller.
        Gto(GameFormat.CashGame, 100, "GTO 100bb", "BTN", "rfi-btn", "BB", "bb-call-btn", "GTO · Open BTN vs Défense BB"),
        Gto(GameFormat.CashGame, 100, "GTO 100bb", "BB", "bb-call-btn", "BTN", "rfi-btn", "GTO · Défense BB vs Open BTN"),
        Gto(GameFormat.CashGame, 100, "GTO 100bb", "CO", "rfi-co", "BB", "bb-call-co", "GTO · Open CO vs Défense BB"),
        Gto(GameFormat.CashGame, 100, "GTO 100bb", "CO", "rfi-co", "BTN", "btn-3bet-vs-co", "GTO · Open CO face au 3-bet BTN"),
        Gto(GameFormat.CashGame, 100, "GTO 100bb", "BTN", "rfi-btn", "SB", "sb-3bet-vs-btn", "GTO · Open BTN face au 3-bet SB"),
        Gto(GameFormat.CashGame, 100, "GTO 100bb", "BTN", "rfi-btn", "BB", "bb-3bet-vs-btn", "GTO · Open BTN face au 3-bet BB"),
        Gto(GameFormat.CashGame, 100, "GTO 100bb", "SB", "rfi-sb", "BB", "bb-call-sb", "GTO · Blind war SB vs BB"),

        // Short stack (15-25bb effective and 10bb push/fold)
        Gto(GameFormat.Mtt, 15, "Short stack 15bb", "BTN", "btn-shove-15bb", "BB", "bb-call-btn-shove-15bb", "15bb · Shove BTN vs Call BB"),
        Gto(GameFormat.Mtt, 15, "Short stack 15bb", "BB", "bb-call-btn-shove-15bb", "BTN", "btn-shove-15bb", "15bb · Call BB face au shove BTN"),
        Gto(GameFormat.Mtt, 10, "Short stack 10bb", "SB", "sb-shove-10bb", "BB", "bb-call-sb-shove-10bb", "10bb · Shove SB vs Call BB"),
        Gto(GameFormat.Mtt, 10, "Short stack 10bb", "BB", "bb-call-sb-shove-10bb", "SB", "sb-shove-10bb", "10bb · Call BB face au shove SB"),
        Gto(GameFormat.Mtt, 20, "Short stack 20bb", "CO", "co-open-20bb", "BB", "bb-3bet-shove-vs-co-20bb", "20bb · Open CO face au 3-bet shove BB"),
        Gto(GameFormat.Mtt, 25, "Short stack 25bb", "BTN", "btn-open-25bb", "BB", "bb-call-btn-25bb", "25bb · Open BTN vs Défense BB")
    ];

    private static readonly HitRateProfileTemplate[] Mode2Profiles =
    [
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "UTG", AutoPlayerRole.Opener, "Open Raise Standard", "UTG Open"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "HJ", AutoPlayerRole.Opener, "Open Raise Standard", "HJ Open"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "CO", AutoPlayerRole.Opener, "Open Raise Standard", "CO Open"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "BTN", AutoPlayerRole.Opener, "Open Raise Standard", "BTN Open"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "SB", AutoPlayerRole.Opener, "Open Raise Standard", "SB Open"),
        new(GameFormat.CashGame, 100, "Cash Game 100bb", "BB", AutoPlayerRole.Defender, "Defend BB", "BB Défense"),
        new(GameFormat.Mtt, 50, "MTT 50bb", "CO", AutoPlayerRole.Opener, "Open Raise Standard", "CO Open · MTT 50bb")
    ];

    private static readonly string[] TopPairPlusKeys =
        ["straight_flush", "quads", "full_house", "flush", "straight", "set", "trips", "two_pair", "overpair", "top_pair"];

    private static readonly string[] TwoPairPlusKeys =
        ["straight_flush", "quads", "full_house", "flush", "straight", "set", "trips", "two_pair"];

    private static readonly string[] TripsPlusKeys =
        ["straight_flush", "quads", "full_house", "flush", "straight", "set", "trips"];

    private static readonly string[] StrongAndBigDrawKeys =
        ["straight_flush", "quads", "full_house", "flush", "straight", "set", "trips", "two_pair", "overpair", "top_pair", "flush_draw", "oesd", "combo_draw"];

    private static readonly string[] StraightDrawKeys =
        ["oesd", "gutshot", "combo_draw"];

    private readonly AutoRangeLibrary _library;
    private readonly Random _rng;

    public TrainingQuizService(AutoRangeLibrary library, int? seed = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _rng = seed.HasValue ? new Random(seed.Value) : new Random();
    }

    /// <summary>
    /// Computes question penalty points using points = |real - guessed|^1.5 (0 is perfect).
    /// </summary>
    public static TrainingScoreBreakdown ComputeScore(double actualPercent, double guessedPercent)
    {
        double absError = Math.Abs(actualPercent - guessedPercent);
        double pointsAdded = Math.Pow(absError, 1.5);
        return new TrainingScoreBreakdown(absError, pointsAdded);
    }

    public TrainingQuestion GenerateQuestion(
        TrainingMode mode,
        EquityQuestionScope equityScope = EquityQuestionScope.Mixed,
        int questionIndex = 1) =>
        mode == TrainingMode.Equity
            ? GenerateEquityQuestion(equityScope, questionIndex)
            : GenerateRangeHitRateQuestion();

    private TrainingQuestion GenerateEquityQuestion(EquityQuestionScope scope, int questionIndex)
    {
        var spot = Mode1Spots[_rng.Next(Mode1Spots.Length)];
        string heroRangeText = spot.HeroRangeText ?? _library.ResolveRangeText(spot.Format, spot.StackBb, spot.HeroRole, spot.HeroPos, spot.HeroAction);
        string villainRangeText = spot.VillainRangeText ?? _library.ResolveRangeText(spot.Format, spot.StackBb, spot.VillainRole, spot.VillainPos, spot.VillainAction);

        var heroRange = RangeParser.Parse(heroRangeText);
        var villainRange = RangeParser.Parse(villainRangeText);

        bool isPreflop = scope switch
        {
            EquityQuestionScope.PreflopOnly => true,
            EquityQuestionScope.FlopOnly => false,
            _ => (questionIndex % 2) == 1
        };

        // ~65% Hero holds an exact hand from Hero's range (main exacte vs range), ~35% Range vs Range equity
        bool useExactHeroHand = _rng.NextDouble() < 0.65;

        Card[] chosenBoard = [];
        Combo? chosenHero = null;
        double chosenEquityPct = 0.0;

        var evalOptions = new EquityOptions
        {
            ExactRunoutThreshold = 1_000_000,
            MonteCarloSamples = 300_000,
            Seed = (ulong)_rng.NextInt64(1, long.MaxValue),
            UseParallel = true
        };

        for (int attempt = 0; attempt < 5; attempt++)
        {
            Card[] board = isPreflop ? [] : BoardGenerator.DrawRandomFlop([], _rng);
            HandRange heroStudyRange;
            Combo? sampledHand = null;

            if (useExactHeroHand)
            {
                var validHeroCombos = heroRange.ApplyCardRemoval(CardMask.FromCards(board));
                if (validHeroCombos.IsEmpty) continue;
                var picked = validHeroCombos.CombosSpan[_rng.Next(validHeroCombos.Count)].Combo;
                sampledHand = picked;
                heroStudyRange = HandRange.FromCombos([new WeightedCombo(picked, 1.0)]);
            }
            else
            {
                heroStudyRange = heroRange;
            }

            var eq = EquityCalculator.Calculate([heroStudyRange, villainRange], board, options: evalOptions);
            double pct = PercentageFormatter.ClampPercent(eq.Players[0].Equity * 100.0);

            chosenBoard = board;
            chosenHero = sampledHand;
            chosenEquityPct = pct;

            if (pct >= 12.0 && pct <= 88.0)
            {
                break;
            }
        }

        string streetTag = isPreflop ? "Préflop · Board vide" : $"Flop · {string.Join(" ", chosenBoard.Select(c => c.ToString()))}";
        string prompt = chosenHero is Combo hc
            ? (isPreflop
                ? $"Préflop : vous êtes {spot.HeroPos} avec {hc.Card1} {hc.Card2} issu de « {spot.HeroRangeTitle} ». Quelle est votre équité face à {spot.VillainPos} « {spot.VillainRangeTitle} » ?"
                : $"Flop {string.Join(" ", chosenBoard)} : vous êtes {spot.HeroPos} avec {hc.Card1} {hc.Card2} issu de « {spot.HeroRangeTitle} ». Quelle est votre équité face à {spot.VillainPos} « {spot.VillainRangeTitle} » ?")
            : (isPreflop
                ? $"Préflop : quelle est l'équité globale de votre range {spot.HeroPos} « {spot.HeroRangeTitle} » face à {spot.VillainPos} « {spot.VillainRangeTitle} » ?"
                : $"Flop {string.Join(" ", chosenBoard)} : quelle est l'équité de votre range {spot.HeroPos} « {spot.HeroRangeTitle} » face à {spot.VillainPos} « {spot.VillainRangeTitle} » ?");

        string heroActor = chosenHero is Combo cHand ? $"{cHand.Card1} {cHand.Card2}" : $"Range {spot.HeroPos}";
        string explanation =
            $"{streetTag} · {heroActor} vs {spot.VillainPos} {spot.VillainRangeTitle} · Équité réelle : {PercentageFormatter.Format(chosenEquityPct)}.";

        return new TrainingQuestion(
            TrainingMode.Equity,
            isPreflop,
            isPreflop ? $"Équité Préflop · {spot.SpotTitle}" : $"Équité au Flop · {spot.SpotTitle}",
            $"{spot.FormatLabel} · {streetTag}",
            spot.HeroPos,
            spot.HeroRangeTitle,
            heroRange,
            spot.VillainPos,
            spot.VillainRangeTitle,
            villainRange,
            HandRange.Empty,
            chosenBoard,
            chosenHero,
            prompt,
            chosenEquityPct,
            explanation);
    }

    private TrainingQuestion GenerateRangeHitRateQuestion()
    {
        var profile = Mode2Profiles[_rng.Next(Mode2Profiles.Length)];
        string rangeText = _library.ResolveRangeText(profile.Format, profile.StackBb, profile.Role, profile.Position, profile.Action);
        var baseRange = RangeParser.Parse(rangeText);

        for (int attempt = 0; attempt < 6; attempt++)
        {
            var flop = BoardGenerator.DrawRandomFlop([], _rng);
            var availableRange = baseRange.ApplyCardRemoval(CardMask.FromCards(flop));
            var analysis = PostflopAnalyzer.Analyze(baseRange, flop);
            var allCategories = analysis.MadeHands.Concat(analysis.Draws).ToList();
            var byKey = allCategories.ToDictionary(c => c.Key, StringComparer.Ordinal);

            int suitCount = flop.Select(c => c.Suit).Distinct().Count();
            int qKind = _rng.Next(suitCount <= 2 ? 7 : 5);

            (string prompt, string[] targetKeys, bool invertHighCard) = qKind switch
            {
                0 => ("Quel % de cette range a touché Top Paire ou mieux ?", TopPairPlusKeys, false),
                1 => ("Quel % de cette range a touché Paire ou mieux ?", ["high_card"], true),
                2 => ("Quel % de cette range a touché Double Paire ou mieux ?", TwoPairPlusKeys, false),
                3 => ("Quel % de cette range a touché Brelan ou mieux ?", TripsPlusKeys, false),
                4 => ("Quel % de cette range reste Hauteur / Air ?", ["high_card"], false),
                5 => ("Quel % de cette range a touché Top Paire ou mieux, ou un gros tirage ?", StrongAndBigDrawKeys, false),
                _ => suitCount <= 2
                    ? ("Quel % de cette range a touché un Tirage Couleur ?", ["flush_draw"], false)
                    : ("Quel % de cette range a touché un Tirage Quinte ?", StraightDrawKeys, false)
            };

            var hitRange = BuildDistinctComboUnionRange(availableRange, byKey, targetKeys, invertHighCard);
            double hitPct = availableRange.TotalWeight > 0
                ? PercentageFormatter.ClampPercent(hitRange.TotalWeight / availableRange.TotalWeight * 100.0)
                : 0.0;

            if (hitPct < 1.0 && attempt < 5)
            {
                continue;
            }

            string flopText = string.Join(" ", flop.Select(c => c.ToString()));
            string topCats = string.Join(" · ",
                allCategories
                    .Where(c => (!invertHighCard && targetKeys.Contains(c.Key)) || (invertHighCard && c.Key != "high_card" && c.Percentage > 0.05))
                    .Where(c => c.Percentage > 0.05)
                    .OrderByDescending(c => c.Percentage)
                    .Take(3)
                    .Select(c => $"{c.Label} {PercentageFormatter.Format(c.Percentage)}"));

            string explanation = string.IsNullOrEmpty(topCats)
                ? $"Sur {flopText} · {profile.Label} touche {PercentageFormatter.Format(hitPct)} · {hitRange.Count}/{availableRange.Count} combos."
                : $"Sur {flopText} · résultat réel : {PercentageFormatter.Format(hitPct)} · {hitRange.Count}/{availableRange.Count} combos · Détail : {topCats}.";

            return new TrainingQuestion(
                TrainingMode.RangeHitRate,
                false,
                $"Lecture de range · {profile.Label}",
                $"{profile.FormatLabel} · Analyse postflop sur {flopText}",
                profile.Position,
                profile.Label,
                availableRange,
                "Cible",
                "Combos qui touchent la question",
                HandRange.Empty,
                hitRange,
                flop,
                null,
                prompt,
                hitPct,
                explanation);
        }

        var fallbackFlop = Card.ParseCards("Qs 9h 4d");
        var fallbackAvail = baseRange.ApplyCardRemoval(CardMask.FromCards(fallbackFlop));
        var fallbackAnalysis = PostflopAnalyzer.Analyze(baseRange, fallbackFlop);
        var fallbackByKey = fallbackAnalysis.MadeHands.Concat(fallbackAnalysis.Draws).ToDictionary(c => c.Key, StringComparer.Ordinal);
        var fallbackHit = BuildDistinctComboUnionRange(fallbackAvail, fallbackByKey, TopPairPlusKeys, false);
        double fallbackPct = fallbackAvail.TotalWeight > 0
            ? PercentageFormatter.ClampPercent(fallbackHit.TotalWeight / fallbackAvail.TotalWeight * 100.0)
            : 0.0;

        return new TrainingQuestion(
            TrainingMode.RangeHitRate,
            false,
            $"Lecture de range · {profile.Label}",
            $"{profile.FormatLabel} · Analyse postflop sur Qs 9h 4d",
            profile.Position,
            profile.Label,
            fallbackAvail,
            "Cible",
            "Combos qui touchent la question",
            HandRange.Empty,
            fallbackHit,
            fallbackFlop,
            null,
            "Quel % de cette range a touché Top Paire ou mieux ?",
            fallbackPct,
            $"Résultat réel : {PercentageFormatter.Format(fallbackPct)} · {fallbackHit.Count}/{fallbackAvail.Count} combos.");
    }

    private static HandRange BuildDistinctComboUnionRange(
        HandRange availableRange,
        IReadOnlyDictionary<string, PostflopCategoryResult> byKey,
        string[] keys,
        bool invertKeys)
    {
        var idSet = new HashSet<short>();
        foreach (var k in keys)
        {
            if (byKey.TryGetValue(k, out var cat))
            {
                foreach (var c in cat.MatchingCombos)
                {
                    idSet.Add(c.Id);
                }
            }
        }

        var selected = new List<WeightedCombo>(availableRange.Count);
        foreach (var wc in availableRange.CombosSpan)
        {
            bool match = idSet.Contains(wc.Combo.Id);
            if (invertKeys ? !match : match)
            {
                selected.Add(wc);
            }
        }

        return HandRange.FromCombos(selected);
    }
}
