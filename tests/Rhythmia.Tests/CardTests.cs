using Rhythmia.Api;
using Rhythmia.Cards;
using SkiaSharp;
using System.Text.Json;

namespace Rhythmia.Tests;

public sealed class CardTests
{
    [Fact]
    public void TopRatingsAreSortedAndLimitedWithoutDroppingRadarAxes()
    {
        var data = new SkillChartData(new SkillSummary
        {
            Ratings = Enumerable.Range(0, 8).Select(i => Rating($"Axis {i}", i * 10)).ToList()
        });
        Assert.Equal(8, data.Axes.Count);
        Assert.Equal(new double[] { 70, 60, 50, 40, 30 }, data.TopRatings.Select(r => r.Value));
        Assert.Equal(Enumerable.Range(0, 8).Select(i => $"Axis {i}"), data.Axes.Select(r => r.Axis));
    }

    [Fact]
    public void ScaleIsFixedEvenForNarrowValuesAndZeroIsValid()
    {
        var data = new SkillChartData(new SkillSummary { Ratings = [Rating("A", 0), Rating("B", 41), Rating("C", 42)] });
        Assert.Equal(0, SkillChartData.Minimum);
        Assert.Equal(100, SkillChartData.Maximum);
        Assert.True(data.HasRadar);
        Assert.Equal(0, data.Axes[0].Value);
    }

    [Fact]
    public void MissingInvalidRatingsAndPercentilesAreNotFabricated()
    {
        var data = new SkillChartData(new SkillSummary
        {
            Ratings =
            [
                Rating("Missing", null), Rating("NaN", double.NaN), Rating("Infinity", double.PositiveInfinity),
                Rating("Low", -1), Rating("High", 101), Rating(" ", 40),
                new SkillRating { Axis = "Valid", Value = 25, TopPercent = -1 }
            ]
        });
        Assert.Single(data.Axes);
        Assert.Null(data.Axes[0].TopPercent);
        Assert.Equal("Não informada", data.Axes[0].Family);
        Assert.False(data.HasRadar);
        Assert.Empty(new SkillChartData(new SkillSummary()).Axes);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(9, true)]
    [InlineData(60, true)]
    public void RadarSupportsVariableAxisCounts(int count, bool available)
    {
        var data = new SkillChartData(Summary(count));
        Assert.Equal(count, data.Axes.Count);
        Assert.Equal(available, data.HasRadar);
    }

    [Fact]
    public void FamilyColorsAreStableAcrossOrderingAndCharts()
    {
        var ratings = new[] { Rating("B", 80, "Aim"), Rating("A", 80, "Speed"), Rating("C", 30, "Aim") };
        var data = new SkillChartData(new SkillSummary { Ratings = ratings.ToList() });
        var reversed = new SkillChartData(new SkillSummary { Ratings = ratings.Reverse().ToList() });
        Assert.Equal("A", data.TopRatings[0].Axis);
        Assert.Equal(data.Axes[0].Color, data.Axes[2].Color);
        Assert.Equal(data.Axes[0].Color, reversed.Axes[2].Color);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(SkillChartData.MaximumRatings)]
    public void DistinctFamiliesHaveDistinctColorsIncludingBeyondThePalette(int count)
    {
        var data = new SkillChartData(Summary(count) with
        {
            Ratings = Enumerable.Range(0, count).Select(i => Rating($"Axis {i}", 50, $"Family {i}")).ToList()
        });
        Assert.Equal(count, data.FamilyColors.Values.Distinct().Count());
        Assert.All(data.Axes, axis => Assert.Equal(data.FamilyColors[axis.Family], axis.Color));
        Assert.All(data.TopRatings, axis => Assert.Equal(data.FamilyColors[axis.Family], axis.Color));
    }

    [Fact]
    public void ValidPercentileBoundariesAreRetained()
    {
        var data = new SkillChartData(new SkillSummary
        {
            Ratings =
            [
                new SkillRating { Axis = "A", Value = 100, TopPercent = 0 },
                new SkillRating { Axis = "B", Value = 0, TopPercent = 100 },
                new SkillRating { Axis = "C", Value = 50, TopPercent = double.NaN }
            ]
        });
        Assert.Equal(0d, data.Axes[0].TopPercent);
        Assert.Equal(100d, data.Axes[1].TopPercent);
        Assert.Null(data.Axes[2].TopPercent);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"unknown_shape\":[\"Aim\",42]}")]
    [InlineData("\"\"")]
    public void UnknownStrongestShapesRenderWithoutAssumingFields(string json)
    {
        using var strongest = JsonDocument.Parse(json);
        var skills = Summary(3) with
        {
            Strongest = strongest.RootElement.Clone(),
            Overall = double.PositiveInfinity,
            OverallTopPercent = -1,
            Population = -1,
            Preferences = new SkillPreferences { ArLow = 10, ArHigh = 8, LengthS = double.NaN }
        };
        using var bitmap = SKBitmap.Decode(new SkillCardRenderer().Render(skills, new PlayerOverview()));
        Assert.NotNull(bitmap);
    }

    [Fact]
    public void ExcessiveAxesAreRejectedBeforeAllocatingAnUnboundedImage()
    {
        Assert.Throws<ArgumentException>(() => new SkillCardRenderer().Render(Summary(1200), new PlayerOverview()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThousandsOfDistinctFamiliesAreRejectedPromptlyBeforeColorGeneration(bool render)
    {
        var skills = new SkillSummary
        {
            Ratings = Enumerable.Range(0, 10000).Select(i => Rating($"Axis {i}", 50, $"Family {i}")).ToList()
        };
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() =>
        {
            if (render)
                new SkillCardRenderer().Render(skills, new PlayerOverview());
            else
                _ = new SkillChartData(skills);
        }).WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Contains("limite: 256", exception.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(12)]
    [InlineData(60)]
    public void RenderProducesDecodablePngWithMissingFieldsAndMalformedAvatar(int count)
    {
        var renderer = new SkillCardRenderer();
        var png = renderer.Render(Summary(count), new PlayerOverview { Username = new string('W', 200) }, [1, 2, 3, 4]);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png.Take(8));
        using var bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);
        Assert.Equal(1480, bitmap.Width);
        Assert.True(bitmap.Height >= 920);
        if (count == 60) Assert.True(bitmap.Height > 920);
    }

    [Fact]
    public void RenderAcceptsValidAvatarAndOversizedEncodedDimensionsFallBack()
    {
        using var avatar = new SKBitmap(16, 16);
        avatar.Erase(SKColors.LimeGreen);
        using var image = SKImage.FromBitmap(avatar);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        var renderer = new SkillCardRenderer();
        using var valid = SKBitmap.Decode(renderer.Render(Summary(3), new PlayerOverview(), data.ToArray()));
        Assert.Equal(SKColors.LimeGreen, valid.GetPixel(88, 86));

        using var oversized = new SKBitmap(2049, 1);
        using var oversizedImage = SKImage.FromBitmap(oversized);
        using var oversizedData = oversizedImage.Encode(SKEncodedImageFormat.Png, 100);
        using var fallback = SKBitmap.Decode(renderer.Render(Summary(3), new PlayerOverview(), oversizedData.ToArray()));
        Assert.NotEqual(SKColors.LimeGreen, fallback.GetPixel(88, 86));
    }

    [Fact]
    public void LinuxPngSmokeWithCompleteData()
    {
        using var strongest = JsonDocument.Parse("\"Reading\"");
        var skills = new SkillSummary
        {
            Overall = 76.4,
            OverallTopPercent = 12.8,
            Population = 45231,
            Strongest = strongest.RootElement.Clone(),
            Ratings =
            [
                new SkillRating { Axis = "Precision", Family = "Aim", Value = 71, TopPercent = 18.2 },
                new SkillRating { Axis = "Flow aim", Family = "Aim", Value = 82, TopPercent = 9.1 },
                new SkillRating { Axis = "Reading", Family = "Reading", Value = 91, TopPercent = 3.5 },
                new SkillRating { Axis = "Stamina", Family = "Speed", Value = 65, TopPercent = 25.3 },
                new SkillRating { Axis = "Finger control", Family = "Speed", Value = 78, TopPercent = 11.4 },
                new SkillRating { Axis = "Consistency", Family = "Control", Value = 73, TopPercent = 15.6 },
                new SkillRating { Axis = "Rhythm", Family = "Control", Value = 85, TopPercent = 6.3 }
            ],
            Preferences = new SkillPreferences { SrComfort = 5.7, SrPeak = 7.2, ArLow = 8, ArHigh = 10.3, LengthS = 145 }
        };
        var png = new SkillCardRenderer().Render(skills,
            new PlayerOverview { Username = "Rhythmia Player", GlobalRank = 12345, Pp = 6789.12 });
        using var bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);
        Assert.Equal(1480, bitmap.Width);
        Assert.Equal(950, bitmap.Height);
        var artifact = Environment.GetEnvironmentVariable("RHYTHMIA_CARD_SMOKE_PATH");
        if (!string.IsNullOrEmpty(artifact))
            File.WriteAllBytes(artifact, png);
    }

    private static SkillSummary Summary(int count) => new()
    {
        Ratings = Enumerable.Range(0, count).Select(i => Rating($"Axis {i}", i % 101, $"Family {i % 7}")).ToList()
    };

    private static SkillRating Rating(string axis, double? value, string? family = null) =>
        new() { Axis = axis, Value = value, Family = family };
}
