using PokEV.Engine.Ranges;

namespace PokEV.Engine.Evaluation;

public enum PreflopLine
{
    /// <summary>The first of the two seats opens, the other calls.</summary>
    OpenCall = 0,

    /// <summary>The first seat opens, the other 3-bets, the opener calls.</summary>
    ThreeBetCall = 1
}

public sealed record PreflopSpotPlan(
    string HeroRangeText,
    string VillainRangeText,
    double PotBb,
    double HeroStackBb,
    double VillainStackBb,
    bool? HeroInPosition,
    string Description);

/// <summary>
/// Preflop stage of a spot: from two seats, the effective stack and the line, gives each player's range
/// (auto-range library), the pot reaching the flop and the stacks behind.
/// </summary>
public static class PreflopSpotPlanner
{
    public static PreflopSpotPlan Build(
        AutoRangeLibrary library,
        GameFormat format,
        double stackBb,
        string heroPosition,
        string villainPosition,
        PreflopLine line,
        double openBb = 2.5)
    {
        ArgumentNullException.ThrowIfNull(library);
        int heroOrder = Array.IndexOf(TablePositions.All, heroPosition);
        int villainOrder = Array.IndexOf(TablePositions.All, villainPosition);
        if (heroOrder < 0 || villainOrder < 0 || heroOrder == villainOrder)
        {
            throw new ArgumentException("Hero et Vilain doivent occuper deux places différentes (UTG, HJ, CO, BTN, SB, BB).");
        }

        double stack = Math.Max(1.0, stackBb);
        int libStack = (int)Math.Round(stack);
        bool heroOpens = heroOrder < villainOrder;
        string opener = heroOpens ? heroPosition : villainPosition;
        string other = heroOpens ? villainPosition : heroPosition;

        string openerRange, otherRange, lineText;
        double invested;
        if (line == PreflopLine.ThreeBetCall)
        {
            // 3-bet sizing: ~3x in position, ~4x out of position.
            bool threeBettorInPosition = TablePositions.IsInPosition(other, opener) == true;
            invested = Math.Min(stack, openBb * (threeBettorInPosition ? 3.0 : 4.0));
            openerRange = library.ResolveRangeText(format, libStack, AutoPlayerRole.Defender, opener, "Call 3-Bet");
            otherRange = library.ResolveRangeText(format, libStack, AutoPlayerRole.Defender, other, "3-Bet");
            lineText = $"{opener} open {openBb:0.##}bb, {other} 3-bet {invested:0.##}bb, {opener} call";
        }
        else
        {
            invested = Math.Min(stack, openBb);
            openerRange = library.ResolveRangeText(format, libStack, AutoPlayerRole.Opener, opener, "Open Raise Standard");
            otherRange = other == "BB"
                ? library.ResolveRangeText(format, libStack, AutoPlayerRole.Defender, "BB", "Defend BB")
                : library.ResolveRangeText(format, libStack, AutoPlayerRole.Defender, other, "Call Open");
            lineText = $"{opener} open {invested:0.##}bb, {other} call";
        }

        // Blinds of seats that folded stay in the pot.
        double deadBlinds = (opener != "SB" && other != "SB" ? 0.5 : 0.0) + (opener != "BB" && other != "BB" ? 1.0 : 0.0);
        double pot = 2.0 * invested + deadBlinds;
        double behind = stack - invested;

        return new PreflopSpotPlan(
            heroOpens ? openerRange : otherRange,
            heroOpens ? otherRange : openerRange,
            pot,
            behind,
            behind,
            TablePositions.IsInPosition(heroPosition, villainPosition),
            $"{lineText} · pot {pot:0.##}bb · {behind:0.##}bb effectifs");
    }
}
