using PokEV.Engine.Cards;
using PokEV.Engine.Combos;
using PokEV.Engine.Ranges;
using Xunit;

namespace PokEV.Engine.Tests;

public class RangeParserTests
{
    [Fact]
    public void Parse_StandardPromptExample_ProducesExactCombosAndWeights()
    {
        // TT+ = 5 pairs * 6 = 30 combos (weight 1.0)
        // AJs+ = AJs, AQs, AKs = 3 * 4 = 12 combos (weight 1.0)
        // KQo = 12 combos (weight 1.0)
        // 50%:A5s = 4 combos (weight 0.5)
        var range = RangeParser.Parse("TT+, AJs+, KQo, 50%:A5s");

        Assert.Equal(58, range.Count);
        Assert.Equal(56.0, range.TotalWeight, precision: 9);

        Assert.Equal(1.0, range.GetWeight(Combo.Parse("TsTh")));
        Assert.Equal(1.0, range.GetWeight(Combo.Parse("AsJs")));
        Assert.Equal(1.0, range.GetWeight(Combo.Parse("KhQd")));
        Assert.Equal(0.5, range.GetWeight(Combo.Parse("Ah5h")));
        Assert.Equal(0.0, range.GetWeight(Combo.Parse("9s9h")));
        Assert.Equal(0.0, range.GetWeight(Combo.Parse("Ah5d")));
    }

    [Theory]
    [InlineData("AA", 6, 6.0)]
    [InlineData("TT+", 30, 30.0)]
    [InlineData("66-99", 24, 24.0)]
    [InlineData("99-66", 24, 24.0)]
    [InlineData("AKs", 4, 4.0)]
    [InlineData("AKo", 12, 12.0)]
    [InlineData("AK", 16, 16.0)]
    [InlineData("AJs+", 12, 12.0)]
    [InlineData("KQo+", 12, 12.0)]
    [InlineData("AT+", 64, 64.0)]
    [InlineData("86s+", 8, 8.0)]
    [InlineData("A9s-AJs", 12, 12.0)]
    [InlineData("54s-87s", 16, 16.0)]
    [InlineData("64o-97o", 48, 48.0)]
    [InlineData("AhKs", 1, 1.0)]
    [InlineData("random", 1326, 1326.0)]
    [InlineData("50%:AA", 6, 3.0)]
    [InlineData("50%:22", 6, 3.0)]
    [InlineData("22:50%", 6, 3.0)]
    [InlineData("0.5:99", 6, 3.0)]
    [InlineData("50:22", 6, 3.0)]
    [InlineData("0.25:AKs", 4, 1.0)]
    [InlineData("A5s:50%", 4, 2.0)]
    [InlineData("50%:(AA, KK)", 12, 6.0)]
    [InlineData("AA, 50%:AsAh", 6, 5.5)]
    public void Parse_VariousStandardFormats_ReturnsExpectedCountsAndWeights(
        string rangeText,
        int expectedCombos,
        double expectedWeight)
    {
        var range = RangeParser.Parse(rangeText);
        Assert.Equal(expectedCombos, range.Count);
        Assert.Equal(expectedWeight, range.TotalWeight, precision: 9);
    }

    [Fact]
    public void Parse_ZeroWeightOverridesAndRemovesCombos()
    {
        var range = RangeParser.Parse("AA, 0%:AsAh");
        Assert.Equal(5, range.Count);
        Assert.Equal(0.0, range.GetWeight(Combo.Parse("AsAh")));
        Assert.Equal(1.0, range.GetWeight(Combo.Parse("AdAc")));
    }

    [Theory]
    [InlineData("AAs")]
    [InlineData("AAo")]
    [InlineData("AhAh")]
    [InlineData("150%:AA")]
    [InlineData("-10%:AA")]
    [InlineData("AA-AKs")]
    [InlineData("50%:(AA, KK")]
    [InlineData("Ax")]
    public void Parse_InvalidExpressions_ThrowsRangeParseException(string invalidText)
    {
        Assert.Throws<RangeParseException>(() => RangeParser.Parse(invalidText));
        Assert.False(RangeParser.TryParse(invalidText, out _));
    }
}
