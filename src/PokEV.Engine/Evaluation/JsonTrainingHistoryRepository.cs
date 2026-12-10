using System.Text.Json;
using System.Text.Json.Serialization;

namespace PokEV.Engine.Evaluation;

public enum TrainingPeriod
{
    OneMonth = 0,
    OneYear = 1,
    All = 2
}

public sealed record TrainingSessionRecord(
    string Id,
    TrainingMode Mode,
    DateTimeOffset CompletedAt,
    double TotalScore,
    double AverageErrorPercent,
    int QuestionCount);

/// <summary>
/// Thread-safe local JSON persistence for completed 10-question Training sessions.
/// </summary>
public sealed class JsonTrainingHistoryRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _sync = new();

    public string FilePath { get; }

    public JsonTrainingHistoryRepository(string? filePath = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            FilePath = Path.Combine(appData, "PokEV", "training_history.json");
        }
        else
        {
            FilePath = filePath;
        }
    }

    public IReadOnlyList<TrainingSessionRecord> LoadAll()
    {
        lock (_sync)
        {
            if (!File.Exists(FilePath))
            {
                return [];
            }

            try
            {
                string json = File.ReadAllText(FilePath);
                var list = JsonSerializer.Deserialize<List<TrainingSessionRecord>>(json, JsonOptions);
                return list is null
                    ? []
                    : list.OrderBy(r => r.CompletedAt).ToList();
            }
            catch
            {
                return [];
            }
        }
    }

    public void Append(TrainingSessionRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        lock (_sync)
        {
            var list = LoadAll().ToList();
            list.Add(record);

            string? dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(list.OrderBy(r => r.CompletedAt).ToList(), JsonOptions);
            File.WriteAllText(FilePath, json);
        }
    }

    public static IReadOnlyList<TrainingSessionRecord> FilterByPeriod(
        IReadOnlyList<TrainingSessionRecord> records,
        TrainingPeriod period,
        DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        DateTimeOffset reference = now ?? DateTimeOffset.UtcNow;

        return period switch
        {
            TrainingPeriod.OneMonth => records.Where(r => r.CompletedAt >= reference.AddMonths(-1)).OrderBy(r => r.CompletedAt).ToList(),
            TrainingPeriod.OneYear => records.Where(r => r.CompletedAt >= reference.AddYears(-1)).OrderBy(r => r.CompletedAt).ToList(),
            _ => records.OrderBy(r => r.CompletedAt).ToList()
        };
    }
}
