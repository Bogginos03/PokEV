using System.Text.Json;
using System.Text.Json.Serialization;

namespace PokEV.Engine.Ranges;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GameFormat
{
    CashGame = 0,
    Mtt = 1,
    Expresso = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AutoPlayerRole
{
    Opener = 0,
    Defender = 1
}

public sealed record AutoRangeProfile(
    GameFormat Format,
    int StackBb,
    AutoPlayerRole Role,
    string Position,
    string Action,
    string Range);

public sealed record AutoRangeConfigDocument(IReadOnlyList<AutoRangeProfile> Profiles);

/// <summary>
/// Manages preconfigured GTO/solver-inspired ranges indexed by GameFormat, Stack Depth (bb),
/// Player Role, Position, and Action, backed by an editable JSON configuration file.
/// </summary>
public sealed class AutoRangeLibrary
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly Dictionary<(GameFormat, int, AutoPlayerRole, string, string), AutoRangeProfile> _index = new();

    public IReadOnlyList<AutoRangeProfile> Profiles { get; }

    public AutoRangeLibrary(IEnumerable<AutoRangeProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        var list = profiles.ToList();
        Profiles = list;
        foreach (var p in list)
        {
            _index[(p.Format, p.StackBb, p.Role, p.Position.ToUpperInvariant(), p.Action.ToUpperInvariant())] = p;
        }
    }

    public static IReadOnlyList<int> GetStackDepths(GameFormat format) =>
        format switch
        {
            GameFormat.Expresso => [7, 14, 25],
            _ => [25, 50, 100]
        };

    public static IReadOnlyList<string> GetStandardPositions(GameFormat format) =>
        format == GameFormat.Expresso
            ? ["BTN", "SB", "BB"]
            : ["UTG", "HJ", "CO", "BTN", "SB", "BB"];

    public static IReadOnlyList<string> GetPositions(GameFormat format, AutoPlayerRole role) =>
        (format, role) switch
        {
            (GameFormat.Expresso, AutoPlayerRole.Opener) => ["BTN", "SB", "BB"],
            (GameFormat.Expresso, AutoPlayerRole.Defender) => ["SB", "BB", "BTN"],
            (_, AutoPlayerRole.Opener) => ["UTG", "HJ", "CO", "BTN", "SB"],
            (_, AutoPlayerRole.Defender) => ["HJ", "CO", "BTN", "SB", "BB"],
            _ => ["BTN", "BB"]
        };

    public static IReadOnlyList<string> GetActions(AutoPlayerRole role) =>
        role switch
        {
            AutoPlayerRole.Opener => ["Open Raise Standard", "3-Bet", "Limp", "Push / All-in"],
            AutoPlayerRole.Defender => ["Call Open", "3-Bet", "Call 3-Bet", "Defend BB"],
            _ => ["Open Raise Standard"]
        };

    public bool TryGetProfile(
        GameFormat format,
        int stackBb,
        AutoPlayerRole role,
        string position,
        string action,
        out AutoRangeProfile? profile)
    {
        return _index.TryGetValue(
            (format, stackBb, role, position.ToUpperInvariant(), action.ToUpperInvariant()),
            out profile);
    }

    public string ResolveRangeText(
        GameFormat format,
        int stackBb,
        AutoPlayerRole role,
        string position,
        string action)
    {
        if (TryGetProfile(format, stackBb, role, position, action, out var profile) && profile is not null)
        {
            return profile.Range;
        }

        // Fallback to closest stack depth in same format/role/position/action
        var sameKey = Profiles
            .Where(p => p.Format == format &&
                        p.Role == role &&
                        p.Position.Equals(position, StringComparison.OrdinalIgnoreCase) &&
                        p.Action.Equals(action, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => Math.Abs(p.StackBb - stackBb))
            .FirstOrDefault();

        return sameKey?.Range ?? "TT+, AJs+, KQo";
    }

    /// <summary>
    /// Resolves the standard range for a seat position without requiring a separate Action selector:
    /// UTG/HJ/CO/BTN/SB load their standard Open Raise range, while BB loads its standard BB range.
    /// </summary>
    public string ResolveStandardPositionRangeText(GameFormat format, int stackBb, string position)
    {
        if (position.Equals("BB", StringComparison.OrdinalIgnoreCase))
        {
            return ResolveRangeText(format, stackBb, AutoPlayerRole.Defender, "BB", "Defend BB");
        }

        return ResolveRangeText(format, stackBb, AutoPlayerRole.Opener, position, "Open Raise Standard");
    }

    public static AutoRangeLibrary LoadOrCreateDefault(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (File.Exists(filePath))
        {
            return LoadFromFile(filePath);
        }

        var defaultLib = CreateDefault();
        defaultLib.SaveToFile(filePath);
        return defaultLib;
    }

    public static AutoRangeLibrary LoadFromFile(string filePath)
    {
        string json = File.ReadAllText(filePath);
        var doc = JsonSerializer.Deserialize<AutoRangeConfigDocument>(json, JsonOptions)
            ?? throw new InvalidDataException($"Invalid auto-range config file: '{filePath}'.");
        return new AutoRangeLibrary(doc.Profiles);
    }

    public void SaveToFile(string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(new AutoRangeConfigDocument(Profiles), JsonOptions);
        File.WriteAllText(filePath, json);
    }

    public static AutoRangeLibrary CreateDefault()
    {
        var profiles = new List<AutoRangeProfile>();

        foreach (GameFormat format in Enum.GetValues<GameFormat>())
        {
            foreach (int stack in GetStackDepths(format))
            {
                foreach (var pos in GetPositions(format, AutoPlayerRole.Opener))
                {
                    foreach (var action in GetActions(AutoPlayerRole.Opener))
                    {
                        profiles.Add(new AutoRangeProfile(
                            format,
                            stack,
                            AutoPlayerRole.Opener,
                            pos,
                            action,
                            BuildDefaultOpenerRange(format, stack, pos, action)));
                    }
                }

                foreach (var pos in GetPositions(format, AutoPlayerRole.Defender))
                {
                    foreach (var action in GetActions(AutoPlayerRole.Defender))
                    {
                        profiles.Add(new AutoRangeProfile(
                            format,
                            stack,
                            AutoPlayerRole.Defender,
                            pos,
                            action,
                            BuildDefaultDefenderRange(format, stack, pos, action)));
                    }
                }
            }
        }

        return new AutoRangeLibrary(profiles);
    }

    private static string BuildDefaultOpenerRange(GameFormat format, int stack, string pos, string action)
    {
        if (action == "Limp")
        {
            if (format == GameFormat.Expresso)
            {
                return pos switch
                {
                    "SB" when stack <= 14 => "22-77, A2s-A9s, K4s-KTs, Q6s-QTs, J7s+, T7s+, 97s+, 86s+, 75s+, 65s, 54s, A2o-A9o, K8o-KJo, Q9o+, J9o+, T9o, 50%:AA, 50%:KK",
                    "SB" => "22-66, A2s-A8s, K5s-K9s, Q7s-Q9s, J8s+, T8s+, 97s+, 87s, 76s, 65s, A2o-A8o, K9o-KJo, QTo+, JTo, 30%:AA",
                    "BTN" when stack <= 14 => "22-55, A2s-A7s, K6s-K9s, Q8s+, J8s+, T8s+, 98s, 87s, A7o-A9o, KTo+, QTo+",
                    _ => "22-66, A2s-A5s, K8s-KTs, Q9s+, J9s+, T9s, 98s, KTo+, QJo"
                };
            }

            return pos switch
            {
                "SB" => "22-66, A2s-A7s, K5s-K9s, Q7s-Q9s, J8s+, T8s+, 97s+, 87s, 76s, A7o-A9o, K9o-KTo, QTo+, 25%:AA",
                "BTN" => "22-55, A2s-A5s, K7s-K9s, Q9s+, J9s+, T8s+, 98s, 87s, A8o-A9o, KTo, QJo",
                _ => "22-55, A2s-A5s, K9s-KTs, QTs+, JTs, T9s, A9o-ATo"
            };
        }

        if (action == "Push / All-in")
        {
            if (format == GameFormat.Expresso)
            {
                return (pos, stack) switch
                {
                    ("BTN", <= 7) => "22+, A2s+, K4s+, Q7s+, J8s+, T8s+, 98s, A2o+, K8o+, Q9o+, JTo",
                    ("SB", <= 7) => "22+, A2s+, K2s+, Q4s+, J6s+, T7s+, 97s+, 86s+, 75s+, 65s, A2o+, K4o+, Q7o+, J8o+, T8o+, 98o",
                    ("SB", <= 14) => "22-99, A2s-AJs, K9s+, QTs+, JTs, A7o-AQo, KJo+, QJo",
                    ("BTN", <= 14) => "22-88, A2s-ATs, KTs+, QJs, A8o-AJo, KQo",
                    _ => "66-JJ, A9s-AQs, KQs, AJo+, KQo"
                };
            }

            return (pos, stack) switch
            {
                ("UTG", <= 10) => "55+, A9s+, KQs, AJo+, KQo",
                ("HJ", <= 10) => "44+, A7s+, KTs+, QJs, ATo+, KQo",
                ("CO", <= 10) => "22+, A2s+, K9s+, QTs+, JTs, A8o+, KJo+, QJo",
                ("BTN", <= 10) => "22+, A2s+, K5s+, Q8s+, J8s+, T8s+, 98s, A2o+, K9o+, QTo+, JTo",
                ("SB", <= 10) => "22+, A2s+, K2s+, Q5s+, J7s+, T7s+, 97s+, 87s, A2o+, K6o+, Q8o+, J9o+, T9o",
                (_, <= 25) => "22-88, A2s-A9s, AJo, KQs, 50%:AK",
                _ => "QQ+, AK"
            };
        }

        if (action == "3-Bet")
        {
            if (format == GameFormat.Expresso)
            {
                return stack <= 14
                    ? "77+, A9s+, KTs+, QJs, AJo+, KQo, 50%:A5s, 50%:A4s"
                    : "88+, ATs+, KJs+, QJs, AQo+, KQo, A5s, A4s, 50%:76s";
            }

            return (pos, stack) switch
            {
                ("UTG", _) => "QQ+, AKs, AKo, 50%:JJ, 50%:AQs",
                ("HJ", _) => "JJ+, AQs+, AKo, 50%:A5s, 50%:KQs",
                ("CO", _) => "TT+, AJs+, KQs, AQo+, A5s, A4s, 50%:KJs, 50%:98s",
                ("BTN", <= 25) => "99+, ATs+, KJs+, QJs, AJo+, KQo, A5s, A4s",
                ("BTN", _) => "TT+, AJs+, KQs, AQo+, A5s-A3s, KTs, QTs, 50%:87s, 50%:76s",
                ("SB", _) => "99+, ATs+, KJs+, QJs, AJo+, KQo, A5s-A4s, 50%:JTs, 50%:65s",
                _ => "QQ+, AK"
            };
        }

        // Open Raise Standard
        if (format == GameFormat.Expresso)
        {
            return (pos, stack) switch
            {
                ("BTN", <= 7) => "44+, A4s+, K9s+, QTs+, JTs, A8o+, KTo+, QJo",
                ("BTN", <= 14) => "33+, A2s+, K7s+, Q9s+, J9s+, T8s+, 98s, 87s, A5o+, K9o+, QTo+, JTo",
                ("BTN", _) => "22+, A2s+, K5s+, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, 65s, A4o+, K9o+, Q9o+, JTo",
                ("SB", <= 7) => "55+, A7s+, KTs+, QJs, A9o+, KJo+",
                ("SB", <= 14) => "44+, A2s+, K8s+, Q9s+, J9s+, T9s, 98s, A7o+, KTo+, QJo",
                ("SB", _) => "22+, A2s+, K6s+, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, A5o+, K9o+, QTo+, JTo",
                _ => "22+, A2s+, K7s+, Q9s+, J9s+, T9s, A7o+, KTo+, QJo"
            };
        }

        if (format == GameFormat.Mtt && stack <= 25)
        {
            return pos switch
            {
                "UTG" => "77+, ATs+, KQs, AQo+, 50%:AJo, 50%:KJs",
                "HJ" => "66+, A9s+, KJs+, QJs, JTs, AJo+, KQo",
                "CO" => "55+, A5s+, K9s+, QTs+, JTs, T9s, 98s, A9o+, KJo+, QJo",
                "BTN" => "22+, A2s+, K7s+, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, A7o+, K9o+, QTo+, JTo",
                "SB" => "22+, A2s+, K6s+, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, A6o+, K9o+, QTo+, JTo",
                _ => "66+, ATs+, KJs+, AJo+"
            };
        }

        // Cash Game / Deep MTT (50bb-100bb)
        return pos switch
        {
            "UTG" => "66+, ATs+, KJs+, QJs, JTs, AJo+, KQo, 50%:55, 50%:T9s",
            "HJ" => "55+, A9s+, A5s, KTs+, QTs+, J9s+, T9s, 98s, ATo+, KJo+, QJo",
            "CO" => "44+, A2s+, K9s+, Q9s+, J9s+, T8s+, 98s, 87s, 76s, 65s, A9o+, KTo+, QTo+, JTo",
            "BTN" => "22+, A2s+, K5s+, Q7s+, J7s+, T7s+, 97s+, 86s+, 75s+, 65s, 54s, A7o+, A5o, K9o+, Q9o+, J9o+, T9o",
            "SB" => "22+, A2s+, K6s+, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, 65s, 54s, A8o+, KTo+, QTo+, JTo",
            _ => "66+, ATs+, KJs+, AJo+"
        };
    }

    private static string BuildDefaultDefenderRange(GameFormat format, int stack, string pos, string action)
    {
        if (action == "Call 3-Bet")
        {
            if (format == GameFormat.Expresso)
            {
                return stack <= 14
                    ? "55-JJ, A9s-AQs, KTs-KQs, QJs, JTs, AJo-AQo, KQo"
                    : "66-JJ, A9s-AQs, KTs-KQs, QTs+, JTs, T9s, AJo-AQo, KQo";
            }

            return stack <= 25
                ? "66-JJ, ATs-AQs, KJs+, QJs, AQo, KQo"
                : "66-JJ, A9s-AQs, KTs-KQs, QTs+, JTs, T9s, 98s, AQo, 50%:AJo, 50%:KQo";
        }

        if (action == "3-Bet")
        {
            if (format == GameFormat.Expresso)
            {
                return stack <= 14
                    ? "66+, A8s+, KTs+, QJs, ATo+, KQo, A5s, A4s"
                    : "88+, ATs+, KJs+, QJs, AJo+, KQo, A5s, A4s, 50%:K9s";
            }

            return (pos, stack) switch
            {
                ("HJ", _) => "QQ+, AKs, AKo, 50%:JJ, 50%:AQs, 50%:A5s",
                ("CO", _) => "JJ+, AQs+, AKo, A5s, 50%:TT, 50%:KQs, 50%:AJo",
                ("BTN", _) => "TT+, AJs+, KQs, AQo+, A5s-A4s, KTs, QTs, 50%:87s, 50%:76s",
                ("SB", _) => "TT+, AJs+, KJs+, QJs, AQo+, KQo, A5s, A4s, 50%:98s",
                ("BB", <= 25) => "99+, ATs+, KQs, AJo+, KQo, A5s, A4s",
                ("BB", _) => "JJ+, AQs+, AKo, A5s-A3s, K9s, Q9s, J9s, T8s, 97s, 76s, 50%:AJo",
                _ => "JJ+, AQs+, AKo"
            };
        }

        if (action == "Defend BB")
        {
            if (format == GameFormat.Expresso)
            {
                return stack <= 14
                    ? "22+, A2s+, K2s+, Q4s+, J6s+, T6s+, 96s+, 85s+, 75s+, 64s+, 54s, A2o+, K5o+, Q7o+, J8o+, T8o+, 98o"
                    : "22-99, A2s-AJs, K3s-KQs, Q6s-QJs, J7s+, T7s+, 96s+, 86s+, 75s+, 64s+, 54s, A3o-AJo, K7o+, Q9o+, J9o+, T9o";
            }

            return stack <= 25
                ? "22-99, A2s-ATs, K5s-KQs, Q7s-QJs, J8s+, T8s+, 97s+, 86s+, 75s+, 65s, 54s, A7o-AJo, K9o+, QTo+, JTo"
                : "22-99, A2s-AJs, K4s-KQs, Q6s-QJs, J7s+, T7s+, 96s+, 85s+, 75s+, 64s+, 53s+, A5o-AJo, K9o+, Q9o+, J9o+, T9o";
        }

        // Call Open
        if (format == GameFormat.Expresso)
        {
            return stack <= 14
                ? "22-88, A2s-ATs, K6s-KJs, Q8s+, J8s+, T8s+, 97s+, 87s, 76s, A6o-ATo, K9o+, QTo+, JTo"
                : "22-99, A2s-AJs, K5s-KQs, Q8s-QJs, J8s+, T8s+, 97s+, 86s+, 75s+, 65s, A5o-AJo, K9o+, QTo+, JTo";
        }

        return pos switch
        {
            "HJ" => "55-JJ, ATs-AQs, KJs+, QJs, JTs, T9s, 98s, AQo, 50%:AJo",
            "CO" => "44-TT, A9s-AJs, KTs-KQs, QTs+, JTs, T9s, 98s, 87s, AJo, KQo",
            "BTN" => "22-99, A2s-AJs, K9s-KQs, Q9s-QJs, J9s+, T8s+, 98s, 87s, 76s, 65s, ATo-AJo, KJo+, QJo",
            "SB" => "55-TT, A9s-AJs, KJs-KQs, QJs, JTs, T9s, AJo, KQo",
            "BB" => "22-99, A2s-AJs, K6s-KQs, Q8s-QJs, J8s+, T8s+, 97s+, 86s+, 75s+, 65s, 54s, A7o-AJo, KTo+, QTo+, JTo",
            _ => "44-TT, A9s-AJs, KTs+, QJs, JTs"
        };
    }
}
