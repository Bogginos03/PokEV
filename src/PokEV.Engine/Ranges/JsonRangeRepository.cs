using System.Text.Json;

namespace PokEV.Engine.Ranges;

/// <summary>
/// A user-defined poker range persisted locally for reuse across sessions.
/// </summary>
public sealed record SavedRange(
    string Id,
    string Name,
    string Category,
    string RangeText,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Thread-safe JSON persistence store for user-defined custom ranges.
/// </summary>
public sealed class JsonRangeRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly object _sync = new();

    public string FilePath { get; }

    public JsonRangeRepository(string? filePath = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            FilePath = Path.Combine(appData, "PokEV", "custom_ranges.json");
        }
        else
        {
            FilePath = filePath;
        }
    }

    public IReadOnlyList<SavedRange> LoadAll()
    {
        lock (_sync)
        {
            if (!File.Exists(FilePath))
            {
                return [];
            }

            string json = File.ReadAllText(FilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return [];
            }

            var items = JsonSerializer.Deserialize<List<SavedRange>>(json, JsonOptions);
            return items is null ? [] : items.OrderBy(r => r.Category).ThenBy(r => r.Name).ToList();
        }
    }

    public SavedRange Save(string name, string rangeText, string category = "Mes ranges", string? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(rangeText);

        // Validate syntax before saving
        var parsed = RangeParser.Parse(rangeText);
        if (parsed.IsEmpty)
        {
            throw new RangeParseException("Impossible d'enregistrer une range vide.");
        }

        string trimmedName = name.Trim();
        string trimmedCategory = string.IsNullOrWhiteSpace(category) ? "Mes ranges" : category.Trim();
        string normalizedText = rangeText.Trim();

        lock (_sync)
        {
            var items = LoadAllInternal();
            SavedRange? existing = null;
            int existingIdx = -1;

            if (!string.IsNullOrWhiteSpace(id))
            {
                existingIdx = items.FindIndex(r => string.Equals(r.Id, id, StringComparison.Ordinal));
            }

            if (existingIdx < 0)
            {
                existingIdx = items.FindIndex(r => string.Equals(r.Name, trimmedName, StringComparison.OrdinalIgnoreCase));
            }

            if (existingIdx >= 0)
            {
                existing = items[existingIdx];
            }

            var saved = new SavedRange(
                Id: existing?.Id ?? (string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N")[..12] : id),
                Name: trimmedName,
                Category: trimmedCategory,
                RangeText: normalizedText,
                UpdatedAt: DateTimeOffset.UtcNow);

            if (existingIdx >= 0)
            {
                items[existingIdx] = saved;
            }
            else
            {
                items.Add(saved);
            }

            WriteAllInternal(items);
            return saved;
        }
    }

    public bool Delete(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        lock (_sync)
        {
            var items = LoadAllInternal();
            int removed = items.RemoveAll(r => string.Equals(r.Id, id, StringComparison.Ordinal));
            if (removed > 0)
            {
                WriteAllInternal(items);
                return true;
            }

            return false;
        }
    }

    private List<SavedRange> LoadAllInternal()
    {
        if (!File.Exists(FilePath))
        {
            return [];
        }

        string json = File.ReadAllText(FilePath);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<SavedRange>>(json, JsonOptions) ?? [];
    }

    private void WriteAllInternal(List<SavedRange> items)
    {
        string? dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(items, JsonOptions);
        File.WriteAllText(FilePath, json);
    }
}
