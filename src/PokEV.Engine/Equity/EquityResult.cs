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
    double AvailableWeight);

/// <summary>
/// Full result returned by the equity calculator.
/// </summary>
public sealed record EquityResult(
    CalculationMode Mode,
    long RunoutsEvaluated,
    long? ExactTotalRunouts,
    IReadOnlyList<PlayerEquity> Players);
