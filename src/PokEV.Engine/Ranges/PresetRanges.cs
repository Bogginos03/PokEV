using PokEV.Engine.Combos;

namespace PokEV.Engine.Ranges;

/// <summary>
/// Built-in predefined poker range entry for instant on-the-fly analysis.
/// </summary>
public sealed record RangePreset(
    string Id,
    string Name,
    string Category,
    string RangeText,
    string Description)
{
    public HandRange ToHandRange() => RangeParser.Parse(RangeText);

    public double Percentage => ToHandRange().TotalWeight / Combo.TotalCombos * 100.0;
}

/// <summary>
/// Curated collection of standard GTO / Equilab / Flopzilla predefined ranges.
/// </summary>
public static class PresetRanges
{
    /// <summary>Open raise BTN GTO 6-max / MTT 100bb, hands played ≥ 50 % (50 % mixes on the edges).</summary>
    public const string BtnOpenGto = "22+, A2s+, K2s+, Q2s+, J4s+, T6s+, 96s+, 86s+, 75s+, 65s, 54s, A2o+, K5o+, Q7o+, J8o+, T8o+, 98o, 50%:J3s, 50%:T5s, 50%:95s, 50%:85s, 50%:74s, 50%:64s, 50%:53s, 50%:K4o, 50%:Q6o, 50%:J7o, 50%:T7o, 50%:97o, 50%:87o, 50%:76o";

    /// <summary>BB defence vs BTN 2.5bb open, hands played ≥ 50 % (50 % mixes on the edges).</summary>
    public const string BbDefendVsBtnGto = "22-TT, A2s+, K2s+, Q2s+, J2s+, T5s+, 95s+, 85s+, 75s+, 64s+, 54s, A2o+, K5o+, Q7o+, J8o+, T8o+, 98o, 50%:T4s, 50%:84s, 50%:74s, 50%:63s, 50%:53s, 50%:43s, 50%:K4o, 50%:Q6o, 50%:J7o, 50%:T7o, 50%:97o, 50%:87o";

    public static RangePreset Get(string id) => All.First(p => p.Id == id);

    public static IReadOnlyList<RangePreset> All { get; } =
    [
        // Open Raise 6-max RFI
        new("rfi-utg", "UTG Open 6-max", "Open Raise RFI",
            "66+, ATs+, KJs+, QJs, JTs, AJo+, KQo",
            "Range d'ouverture standard UTG en 6-max, ~14%"),
        new("rfi-hj", "HJ Open 6-max", "Open Raise RFI",
            "55+, A9s+, KTs+, QTs+, J9s+, T9s, 98s, ATo+, KJo+, QJo",
            "Range d'ouverture Hijack en 6-max, ~19%"),
        new("rfi-co", "CO Open 6-max", "Open Raise RFI",
            "44+, A5s+, 50%:A2s-A4s, K9s+, Q9s+, J9s+, T8s+, 98s, 87s, 76s, A9o+, KTo+, QTo+, JTo",
            "Range d'ouverture Cutoff en 6-max, ~27%"),
        new("rfi-btn", "BTN Open 6-max", "Open Raise RFI",
            BtnOpenGto,
            "Open raise Bouton GTO 6-max / MTT 100bb : mains jouées ≥ 50 %, mix à 50 % sur les bordures, ~50%"),
        new("rfi-sb", "SB Open 6-max", "Open Raise RFI",
            "22+, A2s+, K6s+, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, 65s, A8o+, KTo+, QTo+, JTo",
            "Range d'ouverture Small Blind en 6-max, ~38%"),

        // 3-Bet & Défense
        new("3bet-value", "3-Bet Value", "3-Bet & Défense",
            "QQ+, AKs, AKo",
            "Noyau de 3-bet en value très serré, ~4%"),
        new("3bet-polar", "3-Bet Polarisé", "3-Bet & Défense",
            "QQ+, AK, A5s, A4s, 50%:KJs, 50%:76s",
            "Range de 3-bet polarisée value + bluffs connectés/bloqueurs, ~6%"),
        new("bb-call-btn", "BB Défense vs BTN", "3-Bet & Défense",
            BbDefendVsBtnGto,
            "Défense BB (call, 3-bets value inclus) face à un open BTN 2,5bb : fréquences ≥ 50 %, ~58%"),

        // Spots GTO de référence (6-max cash / MTT 100bb, solveurs simplifiés : mains ≥ 50 %, mix à 50 %)
        new("bb-call-co", "BB Défense vs CO", "GTO Référence",
            "22-99, A2s-AJs, K5s-KJs, Q7s-QJs, J7s+, T7s+, 97s+, 86s+, 75s+, 64s+, 54s, A9o-AJo, KTo+, QTo+, JTo, 50%:K4s, 50%:Q6s, 50%:A8o, 50%:K9o, 50%:Q9o, 50%:J9o, 50%:T9o",
            "Défense BB face à un open CO 2,5bb, ~38%"),
        new("btn-3bet-vs-co", "BTN 3-Bet vs CO", "GTO Référence",
            "TT+, AQs+, AKo, KQs, A5s, A4s, 50%:99, 50%:AJs, 50%:KJs, 50%:QJs, 50%:76s, 50%:65s, 50%:AQo",
            "3-bet Bouton face à un open CO : value + bluffs à bloqueurs, ~6%"),
        new("sb-3bet-vs-btn", "SB 3-Bet vs BTN", "GTO Référence",
            "99+, ATs+, KTs+, QTs+, JTs, A5s-A3s, AJo+, KQo, 50%:88, 50%:A9s, 50%:K9s, 50%:T9s, 50%:98s, 50%:ATo, 50%:KJo",
            "3-bet or fold de la SB face à un open BTN, ~12%"),
        new("bb-3bet-vs-btn", "BB 3-Bet vs BTN", "GTO Référence",
            "TT+, AJs+, KQs, A5s-A3s, AQo+, 50%:99, 50%:ATs, 50%:KJs, 50%:K9s, 50%:Q9s, 50%:J9s, 50%:T8s, 50%:76s, 50%:65s, 50%:AJo, 50%:KQo",
            "3-bet BB face à un open BTN, ~9%"),
        new("bb-call-sb", "BB Défense vs SB", "GTO Référence",
            "22-TT, A2s-AJs, K2s+, Q4s+, J6s+, T6s+, 96s+, 85s+, 75s+, 64s+, 54s, A2o-AJo, K7o+, Q8o+, J8o+, T8o+, 98o, 50%:Q2s-Q3s, 50%:J4s-J5s, 50%:K5o-K6o, 50%:87o",
            "Défense BB face à un open SB 3bb, ~55%"),

        // Short stack MTT (push/fold et open court, approximations de charts Nash / ICM-neutres)
        new("btn-shove-15bb", "BTN Shove 15bb", "Short Stack",
            "22+, A2s+, K5s+, Q8s+, J8s+, T8s+, 98s, 87s, 76s, A2o+, K9o+, QTo+, JTo",
            "Shove Bouton 15bb effectifs, ~35%"),
        new("bb-call-btn-shove-15bb", "BB Call vs BTN Shove 15bb", "Short Stack",
            "22+, A2s+, K6s+, Q9s+, J9s+, T9s, A3o+, KTo+, QJo",
            "Call BB face au shove Bouton 15bb, ~28%"),
        new("sb-shove-10bb", "SB Shove 10bb", "Short Stack",
            "22+, A2s+, K2s+, Q2s+, J4s+, T6s+, 96s+, 85s+, 75s+, 64s+, 54s, A2o+, K4o+, Q8o+, J8o+, T8o+, 98o",
            "Shove Small Blind 10bb effectifs, ~58%"),
        new("bb-call-sb-shove-10bb", "BB Call vs SB Shove 10bb", "Short Stack",
            "22+, A2s+, K2s+, Q6s+, J8s+, T8s+, 98s, A2o+, K7o+, Q9o+, JTo",
            "Call BB face au shove SB 10bb, ~43%"),
        new("co-open-20bb", "CO Open 20bb", "Short Stack",
            "33+, A2s+, K8s+, Q9s+, J9s+, T9s, 98s, A9o+, KTo+, QJo",
            "Open raise Cutoff 20bb effectifs, ~24%"),
        new("bb-3bet-shove-vs-co-20bb", "BB 3-Bet Shove vs CO 20bb", "Short Stack",
            "88+, ATs+, KQs, A5s, AJo+, 50%:77, 50%:A9s, 50%:KJs, 50%:ATo",
            "3-bet shove BB face à un open CO 20bb, ~7%"),
        new("btn-open-25bb", "BTN Open 25bb", "Short Stack",
            "22+, A2s+, K6s+, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, 65s, A5o+, K9o+, QTo+, JTo",
            "Open raise Bouton 25bb effectifs, ~38%"),
        new("bb-call-btn-25bb", "BB Défense vs BTN 25bb", "Short Stack",
            "22-99, A2s-AJs, K2s-KJs, Q5s+, J7s+, T7s+, 97s+, 86s+, 75s+, 65s, 54s, A2o-ATo, K8o+, Q9o+, J9o+, T9o",
            "Défense BB (call) face à un open Bouton 25bb, ~48%"),

        // Analyses rapides / Structures
        new("top-10", "Top 10%", "Analyse Rapide",
            "77+, A9s+, KTs+, QTs+, JTs, AJo+, KQo",
            "Top ~10-13% des mains de départ"),
        new("top-20", "Top 20%", "Analyse Rapide",
            "55+, A7s+, K9s+, Q9s+, J9s+, T9s, ATo+, KJo+, QJo",
            "Top ~20% des mains de départ"),
        new("broadways", "Broadways", "Analyse Rapide",
            "TT+, ATs+, KTs+, QTs+, JTs, ATo+, KTo+, QTo+, JTo",
            "Toutes les combinaisons de cartes hautes T+"),
        new("suited-conn", "Suited Connectors", "Analyse Rapide",
            "54s-JTs",
            "Connecteurs assortis de 54s à JTs"),
        new("all-pairs", "Toutes les paires", "Analyse Rapide",
            "22+",
            "Les 13 paires servies · 78 combos"),
        new("random", "Random 100%", "Analyse Rapide",
            "random",
            "Toutes les 1326 mains possibles")
    ];
}
