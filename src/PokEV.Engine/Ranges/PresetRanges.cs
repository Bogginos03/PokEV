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
    public static IReadOnlyList<RangePreset> All { get; } =
    [
        // Open Raise 6-max (RFI)
        new("rfi-utg", "UTG Open (6-max)", "Open Raise (RFI)",
            "66+, ATs+, KJs+, QJs, JTs, AJo+, KQo",
            "Range d'ouverture standard UTG en 6-max (~14%)"),
        new("rfi-hj", "HJ Open (6-max)", "Open Raise (RFI)",
            "55+, A9s+, KTs+, QTs+, J9s+, T9s, 98s, ATo+, KJo+, QJo",
            "Range d'ouverture Hijack en 6-max (~19%)"),
        new("rfi-co", "CO Open (6-max)", "Open Raise (RFI)",
            "44+, A5s+, 50%:A2s-A4s, K9s+, Q9s+, J9s+, T8s+, 98s, 87s, 76s, A9o+, KTo+, QTo+, JTo",
            "Range d'ouverture Cutoff en 6-max (~27%)"),
        new("rfi-btn", "BTN Open (6-max)", "Open Raise (RFI)",
            "22+, A2s+, K5s+, Q7s+, J7s+, T7s+, 97s+, 86s+, 75s+, 65s, 54s, A7o+, A5o, K9o+, Q9o+, J9o+, T9o",
            "Range d'ouverture Bouton en 6-max (~43%)"),
        new("rfi-sb", "SB Open (6-max)", "Open Raise (RFI)",
            "22+, A2s+, K6s+, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, 65s, A8o+, KTo+, QTo+, JTo",
            "Range d'ouverture Small Blind en 6-max (~38%)"),

        // 3-Bet & Défense
        new("3bet-value", "3-Bet Value (QQ+, AK)", "3-Bet & Défense",
            "QQ+, AKs, AKo",
            "Noyau de 3-bet en value très serré (~4%)"),
        new("3bet-polar", "3-Bet Polarisé", "3-Bet & Défense",
            "QQ+, AK, A5s, A4s, 50%:KJs, 50%:76s",
            "Range de 3-bet polarisée value + bluffs connectés/bloqueurs (~6%)"),
        new("bb-call-btn", "BB Call vs BTN", "3-Bet & Défense",
            "22-99, A2s-AJs, K7s-KQs, Q8s-QJs, J8s+, T8s+, 97s+, 86s+, 75s+, 65s, 54s, A8o-AJo, KTo+, QTo+, JTo",
            "Range typique de défense par call en BB face à un open BTN (~32%)"),

        // Analyses rapides / Structures
        new("top-10", "Top 10%", "Analyse Rapide",
            "77+, A9s+, KTs+, QTs+, JTs, AJo+, KQo",
            "Top ~10-13% des mains de départ"),
        new("top-20", "Top 20%", "Analyse Rapide",
            "55+, A7s+, K9s+, Q9s+, J9s+, T9s, ATo+, KJo+, QJo",
            "Top ~20% des mains de départ"),
        new("broadways", "Broadways", "Analyse Rapide",
            "TT+, ATs+, KTs+, QTs+, JTs, ATo+, KTo+, QTo+, JTo",
            "Toutes les combinaisons de cartes hautes (T+)"),
        new("suited-conn", "Suited Connectors", "Analyse Rapide",
            "54s-JTs",
            "Connecteurs assortis de 54s à JTs"),
        new("all-pairs", "Toutes les paires", "Analyse Rapide",
            "22+",
            "Les 13 paires servies (78 combos)"),
        new("random", "Random (100%)", "Analyse Rapide",
            "random",
            "Toutes les 1326 mains possibles")
    ];
}
