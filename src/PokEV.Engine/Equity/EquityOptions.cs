namespace PokEV.Engine.Equity;

/// <summary>
/// Configuration options for equity calculation.
/// </summary>
public sealed record EquityOptions
{
    public const long DefaultExactRunoutThreshold = 50_000;
    public const int DefaultMonteCarloSamples = 300_000;

    /// <summary>
    /// Maximum number of total runouts (strictly less than this threshold) that trigger exact enumeration.
    /// Defaults to 50,000.
    /// </summary>
    public long ExactRunoutThreshold { get; init; } = DefaultExactRunoutThreshold;

    /// <summary>
    /// Number of trials to run when using Monte Carlo simulation.
    /// </summary>
    public int MonteCarloSamples { get; init; } = DefaultMonteCarloSamples;

    /// <summary>
    /// Optional deterministic seed for Monte Carlo simulation.
    /// </summary>
    public ulong? Seed { get; init; }

    /// <summary>
    /// Enables multi-threaded execution across CPU cores.
    /// </summary>
    public bool UseParallel { get; init; } = true;
}
