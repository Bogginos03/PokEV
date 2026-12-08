using PokEV.Engine.Combos;
using PokEV.Engine.Ranges;
using Xunit;

namespace PokEV.Engine.Tests;

public class RangeLibraryAndMatrixTests
{
    [Fact]
    public void PresetRanges_AllParseCleanlyWithValidPercentages()
    {
        Assert.NotEmpty(PresetRanges.All);

        var ids = new HashSet<string>();
        foreach (var preset in PresetRanges.All)
        {
            Assert.True(ids.Add(preset.Id), $"Duplicate preset id {preset.Id}");
            var range = preset.ToHandRange();
            Assert.False(range.IsEmpty);
            Assert.InRange(preset.Percentage, 0.1, 100.0);
        }
    }

    [Fact]
    public void JsonRangeRepository_SaveLoadUpdateDelete_PersistsToDisk()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"pokev_test_{Guid.NewGuid():N}");
        string filePath = Path.Combine(tempDir, "ranges.json");

        try
        {
            var repo = new JsonRangeRepository(filePath);
            Assert.Empty(repo.LoadAll());

            var saved1 = repo.Save("Mon 3bet BTN", "QQ+, AK, 50%:A5s", "3-Bet");
            var saved2 = repo.Save("Mon Open CO", "44+, A5s+, K9s+", "Open");

            var loaded = repo.LoadAll();
            Assert.Equal(2, loaded.Count);
            Assert.Contains(loaded, r => r.Id == saved1.Id && r.Name == "Mon 3bet BTN");
            Assert.Contains(loaded, r => r.Id == saved2.Id && r.Name == "Mon Open CO");

            // Update existing by same name
            var updated = repo.Save("Mon 3bet BTN", "JJ+, AK", "3-Bet");
            Assert.Equal(saved1.Id, updated.Id);
            Assert.Equal("JJ+, AK", repo.LoadAll().Single(r => r.Id == saved1.Id).RangeText);

            // Delete
            Assert.True(repo.Delete(saved2.Id));
            Assert.Single(repo.LoadAll());
            Assert.False(repo.Delete("non-existent-id"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void HandMatrix_FromRangeAndSetCellWeight_UpdatesMatrixCorrectly()
    {
        var range = RangeParser.Parse("AA, AKs, 50%:AKo");
        var matrix = HandMatrix.FromRange(range);

        // AA is at (0, 0)
        Assert.True(matrix[0, 0].IsPair);
        Assert.Equal("AA", matrix[0, 0].Label);
        Assert.Equal(6, matrix[0, 0].ActiveCombos);
        Assert.Equal(1.0, matrix[0, 0].AverageWeight, precision: 6);

        // AKs is at (0, 1)
        Assert.True(matrix[0, 1].IsSuited);
        Assert.Equal("AKs", matrix[0, 1].Label);
        Assert.Equal(4, matrix[0, 1].ActiveCombos);
        Assert.Equal(1.0, matrix[0, 1].AverageWeight, precision: 6);

        // AKo is at (1, 0)
        Assert.True(matrix[1, 0].IsOffsuit);
        Assert.Equal("AKo", matrix[1, 0].Label);
        Assert.Equal(12, matrix[1, 0].ActiveCombos);
        Assert.Equal(0.5, matrix[1, 0].AverageWeight, precision: 6);

        // Toggle KK (1, 1) at 50%, remove AA (0, 0)
        range = HandMatrix.SetCellWeight(range, 1, 1, 0.5);
        range = HandMatrix.SetCellWeight(range, 0, 0, 0.0);

        Assert.Equal(0.0, range.GetWeight(Combo.Parse("AsAh")));
        Assert.Equal(0.5, range.GetWeight(Combo.Parse("KsKh")));
    }

    [Theory]
    [InlineData("TT+, AJs+, KQo, 50%:A5s")]
    [InlineData("66-99, 54s-87s")]
    [InlineData("AA, 50%:AsAh")]
    [InlineData("random")]
    [InlineData("")]
    public void HandMatrix_FormatCompact_RoundTripsLosslessly(string input)
    {
        var original = RangeParser.Parse(input);
        string formatted = HandMatrix.FormatCompact(original);
        var reparsed = RangeParser.Parse(formatted);

        Assert.Equal(original.Count, reparsed.Count);
        Assert.Equal(original.TotalWeight, reparsed.TotalWeight, precision: 6);
        foreach (var wc in original.Combos)
        {
            Assert.Equal(wc.Weight, reparsed.GetWeight(wc.Combo), precision: 4);
        }
    }
}
