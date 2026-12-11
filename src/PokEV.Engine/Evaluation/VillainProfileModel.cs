namespace PokEV.Engine.Evaluation;

/// <summary>6-max seats, and who is in position postflop.</summary>
public static class TablePositions
{
    public static readonly string[] All = ["UTG", "HJ", "CO", "BTN", "SB", "BB"];

    // Postflop acting order: SB acts first, BTN acts last.
    private static int PostflopOrder(string? position) => position switch
    {
        "SB" => 0,
        "BB" => 1,
        "UTG" => 2,
        "HJ" => 3,
        "CO" => 4,
        "BTN" => 5,
        _ => -1
    };

    /// <summary>True when <paramref name="player"/> acts after <paramref name="opponent"/> postflop; null when unknown or same seat.</summary>
    public static bool? IsInPosition(string? player, string? opponent)
    {
        int p = PostflopOrder(player), o = PostflopOrder(opponent);
        if (p < 0 || o < 0 || p == o) return null;
        return p > o;
    }
}

/// <summary>How a hand-strength bucket answers a bet: folds once the bet reaches the threshold, otherwise calls or raises.</summary>
public readonly record struct VillainBucketResponse(double FoldThresholdPctPot, double RaiseFraction)
{
    public bool NeverFolds => FoldThresholdPctPot <= 0.0;

    /// <summary>Fold / call / raise shares (0..1, summing to 1) facing a bet of <paramref name="betPctPot"/> % pot.</summary>
    public (double Fold, double Call, double Raise) At(double betPctPot)
    {
        if (betPctPot > 0.0 && !NeverFolds && betPctPot + 1e-9 >= FoldThresholdPctPot)
        {
            return (1.0, 0.0, 0.0);
        }

        double raise = betPctPot > 0.0 ? RaiseFraction : 0.0;
        return (0.0, 1.0 - raise, raise);
    }
}

/// <summary>
/// Turns a profile (docs/profils-vilain.md) into per-bucket responses, adjusted for position:
/// in position villain floats more (folds later) and raises less; out of position he folds a bit earlier and check-raises more.
/// </summary>
public static class VillainProfileModel
{
    public const double InPositionThresholdFactor = 1.15;
    public const double InPositionRaiseFactor = 0.75;
    public const double OutOfPositionThresholdFactor = 0.90;
    public const double OutOfPositionRaiseFactor = 1.25;

    public static VillainBucketResponse GetResponse(
        VillainProfilePreset profile,
        HandStrengthBucket bucket,
        bool isUnassigned = false,
        bool? villainInPosition = null)
    {
        double threshold = profile.GetThresholdForBucket(bucket, isUnassigned);
        double raise = profile.GetRaisePercentForBucket(bucket, isUnassigned) / 100.0;

        (double tf, double rf) = villainInPosition switch
        {
            true => (InPositionThresholdFactor, InPositionRaiseFactor),
            false => (OutOfPositionThresholdFactor, OutOfPositionRaiseFactor),
            _ => (1.0, 1.0)
        };

        return new VillainBucketResponse(
            threshold <= 0.0 ? 0.0 : threshold * tf,
            Math.Clamp(raise * rf, 0.0, 1.0));
    }

    /// <summary>Whole-range fold / call / raise frequencies for a bucket mix (weights per bucket, any scale).</summary>
    public static (double Fold, double Call, double Raise) GetRangeFrequencies(
        VillainProfilePreset profile,
        IReadOnlyDictionary<HandStrengthBucket, double> bucketWeights,
        double betPctPot,
        bool? villainInPosition = null)
    {
        double total = bucketWeights.Values.Sum(w => Math.Max(0.0, w));
        if (total <= 0.0) return (0.0, 1.0, 0.0);

        double fold = 0.0, call = 0.0, raise = 0.0;
        foreach (var (bucket, weight) in bucketWeights)
        {
            double w = Math.Max(0.0, weight) / total;
            var (f, c, r) = GetResponse(profile, bucket, isUnassigned: false, villainInPosition).At(betPctPot);
            fold += w * f;
            call += w * c;
            raise += w * r;
        }

        return (fold, call, raise);
    }
}
