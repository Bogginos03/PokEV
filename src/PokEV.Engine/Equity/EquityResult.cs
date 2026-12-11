namespace PokEV.Engine.Equity;

/// <summary>
/// Equity breakdown for a single player in a multi-player showdown calculation.
/// </summary>
public sealed record PlayerEquity(
    int PlayerIndex,
    double Equity,
    double WinRate,
    double TieRate,
    double TieEquity,
    int AvailableCombos,
    double AvailableWeight,
    // Monte Carlo only (0 when exact): upper bound sqrt(eq(1-eq)/N) of the standard error on Equity; ties only lower it.
    double StandardError = 0.0);

/// <summary>
/// Full result returned by the equity calculator.
/// </summary>
public sealed record EquityResult(
    CalculationMode Mode,
    long RunoutsEvaluated,
    long? ExactTotalRunouts,
    IReadOnlyList<PlayerEquity> Players);
