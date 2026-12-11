namespace PokEV.Engine.Evaluation;

public sealed record ShortcutAction(string Id, string Label, string DefaultGesture);

/// <summary>
/// Editable keyboard shortcuts. A gesture is a normalized string such as "Ctrl+Z", "Alt+S", "1", "Space";
/// an empty gesture means the action is unassigned.
/// </summary>
public static class ShortcutMap
{
    public static readonly IReadOnlyList<ShortcutAction> Actions =
    [
        new("toggle_mode", "Basculer Flop-E / Equit-E", "P"),
        new("undo", "Annuler", "Ctrl+Z"),
        new("redo", "Rétablir", "Ctrl+Y"),
        new("next_street", "Tirer la street suivante", "Space"),
        new("reset", "Réinitialiser board et filtres", "Escape"),
        new("show_all", "Flop-E : tout afficher (fin d'isolation)", "A"),
        new("select_remaining", "Flop-E : reste dans le filtre actif", "R"),
        new("filter_off", "Flop-E : désactiver le filtre actif", "0"),
        new("filter_1", "Flop-E : filtre 1", "1"),
        new("filter_2", "Flop-E : filtre 2", "2"),
        new("filter_3", "Flop-E : filtre 3", "3"),
        new("filter_4", "Flop-E : filtre 4", "4"),
        new("filter_5", "Flop-E : filtre 5", "5"),
        new("suit_spades", "Pinceau ♠ pique", "Alt+S"),
        new("suit_clubs", "Pinceau ♣ trèfle", "Alt+C"),
        new("suit_hearts", "Pinceau ♥ cœur", "Alt+H"),
        new("suit_diamonds", "Pinceau ♦ carreau", "Alt+D"),
        new("hotness", "Ouvrir Hotness", "H")
    ];

    private static readonly string[] ModifierOrder = ["Ctrl", "Shift", "Alt"];

    /// <summary>Effective map: defaults, replaced by any valid user override (empty string = unassigned).</summary>
    public static Dictionary<string, string> Resolve(IReadOnlyDictionary<string, string>? overrides)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var a in Actions)
        {
            string gesture = a.DefaultGesture;
            if (overrides is not null && overrides.TryGetValue(a.Id, out var custom))
            {
                if (string.IsNullOrWhiteSpace(custom)) gesture = string.Empty;
                else if (Normalize(custom) is string n) gesture = n;
            }

            map[a.Id] = gesture;
        }

        return map;
    }

    /// <summary>Only the entries that differ from the defaults, ready to be saved.</summary>
    public static Dictionary<string, string> ToOverrides(IReadOnlyDictionary<string, string> map) =>
        Actions
            .Where(a => map.TryGetValue(a.Id, out var g) && g != a.DefaultGesture)
            .ToDictionary(a => a.Id, a => map[a.Id], StringComparer.Ordinal);

    /// <summary>"ctrl + z" → "Ctrl+Z", "alt+shift+s" → "Shift+Alt+S", "esc" → "Escape". Null when invalid.</summary>
    public static string? Normalize(string? gesture)
    {
        if (string.IsNullOrWhiteSpace(gesture)) return null;

        var mods = new HashSet<string>(StringComparer.Ordinal);
        string? key = null;
        foreach (var raw in gesture.Split('+', StringSplitOptions.TrimEntries))
        {
            if (raw.Length == 0) return null;
            string? mod = raw.ToLowerInvariant() switch
            {
                "ctrl" or "control" => "Ctrl",
                "shift" => "Shift",
                "alt" => "Alt",
                _ => null
            };

            if (mod is not null)
            {
                mods.Add(mod);
                continue;
            }

            if (key is not null) return null; // two non-modifier keys
            key = NormalizeKey(raw);
        }

        if (key is null) return null;
        return string.Join('+', ModifierOrder.Where(mods.Contains).Append(key));
    }

    private static string NormalizeKey(string raw)
    {
        if (raw.Length == 1) return raw.ToUpperInvariant();
        return raw.ToLowerInvariant() switch
        {
            "esc" or "escape" => "Escape",
            "space" or "espace" => "Space",
            "enter" or "return" => "Enter",
            "tab" => "Tab",
            "del" or "delete" => "Delete",
            _ => char.ToUpperInvariant(raw[0]) + raw[1..].ToLowerInvariant()
        };
    }

    /// <summary>Gestures bound to more than one action, with the actions involved.</summary>
    public static IReadOnlyList<(string Gesture, IReadOnlyList<string> ActionIds)> FindConflicts(IReadOnlyDictionary<string, string> map) =>
        map.Where(kv => !string.IsNullOrEmpty(kv.Value))
            .GroupBy(kv => kv.Value, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .Select(g => (g.Key, (IReadOnlyList<string>)g.Select(kv => kv.Key).OrderBy(id => id, StringComparer.Ordinal).ToList()))
            .ToList();

    /// <summary>Action bound to <paramref name="gesture"/>, or null.</summary>
    public static string? FindAction(IReadOnlyDictionary<string, string> map, string gesture) =>
        map.FirstOrDefault(kv => kv.Value == gesture).Key;

    public static string GetLabel(string actionId) =>
        Actions.FirstOrDefault(a => a.Id == actionId)?.Label ?? actionId;
}
