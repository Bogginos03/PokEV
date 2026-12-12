using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PokEV.Engine.Evaluation;

public sealed record VillainProfilePreset(
    string Id,
    string Name,
    bool IsEnabled,
    bool IsBuiltIn,
    double NutsFoldPct,
    double StrongHandFoldPct,
    double MediumHandFoldPct,
    double BluffCatchFoldPct,
    double DrawFoldPct,
    double TrashFoldPct,
    // % of the hands that continue (do not fold) which raise instead of calling. Null = profile default.
    double? NutsRaisePct = null,
    double? StrongHandRaisePct = null,
    double? MediumHandRaisePct = null,
    double? BluffCatchRaisePct = null,
    double? DrawRaisePct = null,
    double? TrashRaisePct = null)
{
    public double GetRaisePercentForBucket(HandStrengthBucket bucket, bool isUnassigned = false)
    {
        var d = AppSettingsService.GetDefaultRaisePercents(Id);
        if (isUnassigned)
        {
            return TrashRaisePct ?? d[5];
        }

        return bucket switch
        {
            HandStrengthBucket.Nuts => NutsRaisePct ?? d[0],
            HandStrengthBucket.StrongHand => StrongHandRaisePct ?? d[1],
            HandStrengthBucket.MediumHand => MediumHandRaisePct ?? d[2],
            HandStrengthBucket.BluffCatchSdv => BluffCatchRaisePct ?? d[3],
            HandStrengthBucket.Draw => DrawRaisePct ?? d[4],
            _ => TrashRaisePct ?? d[5]
        };
    }

    public double GetThresholdForBucket(HandStrengthBucket bucket, bool isUnassigned = false)
    {
        if (isUnassigned)
        {
            return TrashFoldPct;
        }

        return bucket switch
        {
            HandStrengthBucket.Nuts => NutsFoldPct,
            HandStrengthBucket.StrongHand => StrongHandFoldPct,
            HandStrengthBucket.MediumHand => MediumHandFoldPct,
            HandStrengthBucket.BluffCatchSdv => BluffCatchFoldPct,
            HandStrengthBucket.Draw => DrawFoldPct,
            _ => TrashFoldPct
        };
    }
}

public sealed record AppUserSettings(
    bool OpenRangeDnaByDefault = false,
    bool ShowEqrFeature = false,
    List<VillainProfilePreset>? VillainProfiles = null,
    string? ThemeId = null,
    Dictionary<string, string>? Shortcuts = null,
    bool HideEquityBelowMatrix = false,
    double MatrixCellSizePercent = 0.0)
{
    /// <summary>0 = default matrix height, 100 = square cells (height = width). Scales hand-type rows and pie chart alike.</summary>
    public double MatrixCellSizeFraction => Math.Clamp(MatrixCellSizePercent, 0.0, 100.0) / 100.0;

    public IReadOnlyList<VillainProfilePreset> GetEffectiveProfiles() =>
        AppSettingsService.NormalizeProfiles(VillainProfiles);
}

public static class AppSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static string DefaultFilePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PokEV",
            "settings.json");

    // Values and rationale: docs/profils-vilain.md. Order: Nuts, Strong, Medium, BluffCatch, Draw, Trash.
    // Fold thresholds are "% pot from which the bucket folds" (0 = never folds); ordering per bucket: Tight <= Reg <= Aggro <= Station.
    public static List<VillainProfilePreset> CreateDefaultProfiles() =>
    [
        // Id stays "Standard" so settings saved by older versions keep their edits.
        new("Standard", "Reg", IsEnabled: true, IsBuiltIn: true,
            NutsFoldPct: 0.0, StrongHandFoldPct: 150.0, MediumHandFoldPct: 65.0,
            BluffCatchFoldPct: 40.0, DrawFoldPct: 75.0, TrashFoldPct: 20.0),
        new("Tight", "Tight", IsEnabled: true, IsBuiltIn: true,
            NutsFoldPct: 0.0, StrongHandFoldPct: 120.0, MediumHandFoldPct: 50.0,
            BluffCatchFoldPct: 25.0, DrawFoldPct: 55.0, TrashFoldPct: 10.0),
        new("CallingStation", "Calling station", IsEnabled: true, IsBuiltIn: true,
            NutsFoldPct: 0.0, StrongHandFoldPct: 300.0, MediumHandFoldPct: 200.0,
            BluffCatchFoldPct: 120.0, DrawFoldPct: 150.0, TrashFoldPct: 55.0),
        new("Aggro", "Aggro", IsEnabled: true, IsBuiltIn: true,
            NutsFoldPct: 0.0, StrongHandFoldPct: 180.0, MediumHandFoldPct: 80.0,
            BluffCatchFoldPct: 50.0, DrawFoldPct: 100.0, TrashFoldPct: 30.0),
        new("Custom1", "Perso 1", IsEnabled: false, IsBuiltIn: false,
            NutsFoldPct: 0.0, StrongHandFoldPct: 180.0, MediumHandFoldPct: 80.0,
            BluffCatchFoldPct: 50.0, DrawFoldPct: 90.0, TrashFoldPct: 25.0),
        new("Custom2", "Perso 2", IsEnabled: false, IsBuiltIn: false,
            NutsFoldPct: 0.0, StrongHandFoldPct: 100.0, MediumHandFoldPct: 45.0,
            BluffCatchFoldPct: 20.0, DrawFoldPct: 50.0, TrashFoldPct: 15.0)
    ];

    /// <summary>Default raise share (% of continuing hands) per bucket: Nuts, Strong, Medium, BluffCatch, Draw, Trash.</summary>
    public static double[] GetDefaultRaisePercents(string? profileId) => profileId switch
    {
        "Tight" => [30.0, 10.0, 0.0, 0.0, 0.0, 0.0],         // raises for value only
        "CallingStation" => [10.0, 5.0, 0.0, 0.0, 0.0, 0.0], // calls almost everything, rarely raises
        "Aggro" => [50.0, 30.0, 5.0, 0.0, 35.0, 20.0],       // raises draws and bluffs a lot more
        _ => [35.0, 15.0, 0.0, 0.0, 15.0, 5.0]               // Reg and custom slots
    };

    public static List<VillainProfilePreset> NormalizeProfiles(IReadOnlyList<VillainProfilePreset>? source)
    {
        var defaults = CreateDefaultProfiles();
        if (source is null || source.Count == 0)
        {
            return defaults;
        }

        var byId = source
            .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Id))
            .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var result = new List<VillainProfilePreset>(defaults.Count);
        foreach (var def in defaults)
        {
            if (byId.TryGetValue(def.Id, out var loaded))
            {
                string safeName = string.IsNullOrWhiteSpace(loaded.Name) ? def.Name : loaded.Name.Trim();
                // Older versions shipped these names; follow the renames unless the user picked their own.
                if (def.Id == "Standard" && safeName == "Standard") safeName = def.Name;
                if (def.Id == "CallingStation" && safeName == "Station") safeName = def.Name;
                if (safeName.Length > 24) safeName = safeName[..24];
                var raise = GetDefaultRaisePercents(def.Id);
                result.Add(def with
                {
                    Name = safeName,
                    IsEnabled = def.IsBuiltIn || loaded.IsEnabled,
                    NutsFoldPct = SanitizePct(loaded.NutsFoldPct),
                    StrongHandFoldPct = SanitizePct(loaded.StrongHandFoldPct),
                    MediumHandFoldPct = SanitizePct(loaded.MediumHandFoldPct),
                    BluffCatchFoldPct = SanitizePct(loaded.BluffCatchFoldPct),
                    DrawFoldPct = SanitizePct(loaded.DrawFoldPct),
                    TrashFoldPct = SanitizePct(loaded.TrashFoldPct),
                    NutsRaisePct = SanitizeRaise(loaded.NutsRaisePct, raise[0]),
                    StrongHandRaisePct = SanitizeRaise(loaded.StrongHandRaisePct, raise[1]),
                    MediumHandRaisePct = SanitizeRaise(loaded.MediumHandRaisePct, raise[2]),
                    BluffCatchRaisePct = SanitizeRaise(loaded.BluffCatchRaisePct, raise[3]),
                    DrawRaisePct = SanitizeRaise(loaded.DrawRaisePct, raise[4]),
                    TrashRaisePct = SanitizeRaise(loaded.TrashRaisePct, raise[5])
                });
            }
            else
            {
                result.Add(def);
            }
        }

        return result;
    }

    public static string ExportProfilesText(IReadOnlyList<VillainProfilePreset> profiles)
    {
        var normalized = NormalizeProfiles(profiles);
        var sb = new StringBuilder("POKEV_PROFILES_V1");
        foreach (var p in normalized)
        {
            string escapedName = Uri.EscapeDataString(p.Name);
            sb.Append('|');
            sb.Append(p.Id).Append(':')
              .Append(escapedName).Append(':')
              .Append(p.IsEnabled ? '1' : '0').Append(':')
              .Append(Fmt(p.NutsFoldPct)).Append(',')
              .Append(Fmt(p.StrongHandFoldPct)).Append(',')
              .Append(Fmt(p.MediumHandFoldPct)).Append(',')
              .Append(Fmt(p.BluffCatchFoldPct)).Append(',')
              .Append(Fmt(p.DrawFoldPct)).Append(',')
              .Append(Fmt(p.TrashFoldPct));
            for (int b = 0; b < 6; b++)
            {
                sb.Append(',').Append(Fmt(p.GetRaisePercentForBucket((HandStrengthBucket)b)));
            }
        }

        return sb.ToString();

        static string Fmt(double v) => v <= 0.0 ? "0" : Math.Round(v, 2).ToString(CultureInfo.InvariantCulture);
    }

    public static bool TryImportProfilesText(string? rawText, out List<VillainProfilePreset> profiles, out string error)
    {
        profiles = CreateDefaultProfiles();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(rawText))
        {
            error = "Texte vide.";
            return false;
        }

        string text = rawText.Trim();

        // Accept JSON array/object fallback
        if (text.StartsWith('{') || text.StartsWith('['))
        {
            try
            {
                if (text.StartsWith('['))
                {
                    var list = JsonSerializer.Deserialize<List<VillainProfilePreset>>(text, JsonOptions);
                    if (list is { Count: > 0 })
                    {
                        profiles = NormalizeProfiles(list);
                        return true;
                    }
                }
                else
                {
                    var settingsObj = JsonSerializer.Deserialize<AppUserSettings>(text, JsonOptions);
                    if (settingsObj?.VillainProfiles is { Count: > 0 })
                    {
                        profiles = NormalizeProfiles(settingsObj.VillainProfiles);
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                error = $"JSON invalide : {ex.Message}";
                return false;
            }
        }

        if (!text.StartsWith("POKEV_PROFILES_V1", StringComparison.OrdinalIgnoreCase))
        {
            error = "Format non reconnu (attendu : POKEV_PROFILES_V1|...).";
            return false;
        }

        var parts = text.Split('|', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            error = "Aucun profil trouvé dans le texte.";
            return false;
        }

        var defaultsById = CreateDefaultProfiles().ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var parsed = new List<VillainProfilePreset>();

        for (int i = 1; i < parts.Length; i++)
        {
            var segs = parts[i].Split(':');
            if (segs.Length != 4)
            {
                error = $"Entrée invalide à la position {i}.";
                return false;
            }

            string id = segs[0].Trim();
            if (!defaultsById.TryGetValue(id, out var def))
            {
                continue;
            }

            string name = Uri.UnescapeDataString(segs[1].Trim());
            bool enabled = segs[2].Trim() is "1" or "true" or "TRUE";
            var nums = segs[3].Split(',');
            if (nums.Length is not (6 or 12))
            {
                error = $"6 seuils (ou 6 seuils + 6 % de raise) attendus pour {id}.";
                return false;
            }

            double[] vals = new double[nums.Length];
            for (int k = 0; k < nums.Length; k++)
            {
                string s = nums[k].Trim().Replace(',', '.');
                if (s is "∞" or "inf" or "INF")
                {
                    vals[k] = 0.0;
                }
                else if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                {
                    vals[k] = k < 6 ? SanitizePct(v) : Math.Clamp(v, 0.0, 100.0);
                }
                else
                {
                    error = $"Valeur invalide « {nums[k]} » pour {id}.";
                    return false;
                }
            }

            parsed.Add(def with
            {
                Name = string.IsNullOrWhiteSpace(name) ? def.Name : name,
                IsEnabled = def.IsBuiltIn || enabled,
                NutsFoldPct = vals[0],
                StrongHandFoldPct = vals[1],
                MediumHandFoldPct = vals[2],
                BluffCatchFoldPct = vals[3],
                DrawFoldPct = vals[4],
                TrashFoldPct = vals[5],
                NutsRaisePct = vals.Length == 12 ? vals[6] : null,
                StrongHandRaisePct = vals.Length == 12 ? vals[7] : null,
                MediumHandRaisePct = vals.Length == 12 ? vals[8] : null,
                BluffCatchRaisePct = vals.Length == 12 ? vals[9] : null,
                DrawRaisePct = vals.Length == 12 ? vals[10] : null,
                TrashRaisePct = vals.Length == 12 ? vals[11] : null
            });
        }

        if (parsed.Count == 0)
        {
            error = "Aucun profil valide importé.";
            return false;
        }

        profiles = NormalizeProfiles(parsed);
        return true;
    }

    public static AppUserSettings Load(string? filePath = null)
    {
        string path = filePath ?? DefaultFilePath;
        try
        {
            if (!File.Exists(path))
            {
                return new AppUserSettings(VillainProfiles: CreateDefaultProfiles());
            }

            string json = File.ReadAllText(path);
            var parsed = JsonSerializer.Deserialize<AppUserSettings>(json, JsonOptions);
            if (parsed is null)
            {
                return new AppUserSettings(VillainProfiles: CreateDefaultProfiles());
            }

            return parsed with { VillainProfiles = NormalizeProfiles(parsed.VillainProfiles) };
        }
        catch
        {
            return new AppUserSettings(VillainProfiles: CreateDefaultProfiles());
        }
    }

    public static void Save(AppUserSettings settings, string? filePath = null)
    {
        string path = filePath ?? DefaultFilePath;
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var normalized = settings with { VillainProfiles = NormalizeProfiles(settings.VillainProfiles) };
        string json = JsonSerializer.Serialize(normalized, JsonOptions);
        File.WriteAllText(path, json);
    }

    private static double SanitizeRaise(double? v, double fallback) =>
        v is double d && !double.IsNaN(d) && !double.IsInfinity(d) ? Math.Clamp(d, 0.0, 100.0) : fallback;

    private static double SanitizePct(double v) =>
        v <= 0.0 || double.IsNaN(v) || double.IsInfinity(v)
            ? 0.0
            : Math.Clamp(v, 0.0, 2000.0);
}
