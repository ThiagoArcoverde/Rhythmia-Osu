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
        Assert.NotEqual(data.Axes[0].Color, data.Axes[2].Color);
        Assert.Equal(data.Axes[0].Color, reversed.Axes[2].Color);
        Assert.Equal(data.Axes[2].Color, reversed.Axes[0].Color);
    }

    [Fact]
    public void AimSkillsUseDistinctBlueShadesWithExplicitLightAndDarkExamples()
    {
        var ratings = new[] { Rating("snap_aim", 70, "aim"), Rating("aim_stamina", 60, "aim"), Rating("flow_aim", 50, "aim") };
        var data = new SkillChartData(new SkillSummary { Ratings = ratings.ToList() });
        Assert.Equal("#8fafff", data.FamilyColors["aim"]);
        Assert.Equal(3, data.Axes.Select(axis => axis.Color).Distinct().Count());
        foreach (var axis in data.Axes)
        {
            var color = SKColor.Parse(axis.Color);
            color.ToHsl(out var hue, out _, out _);
            Assert.InRange(hue, 220, 225);
            Assert.Equal(axis.Color, data.TopRatings.Single(item => item.Axis == axis.Axis).Color);
        }
        SKColor.Parse(data.Axes[0].Color).ToHsl(out _, out _, out var snapLightness);
        SKColor.Parse(data.Axes[1].Color).ToHsl(out _, out _, out var staminaLightness);
        Assert.True(snapLightness < staminaLightness);
    }

    [Fact]
    public void TappingUsesRedBaseAndDistinctRedSkillShades()
    {
        var data = new SkillChartData(new SkillSummary
        {
            Ratings = [Rating("speed", 70, "tapping"), Rating("speed_stamina", 60, "tapping"), Rating("finger_control", 50, "tapping")]
        });
        Assert.Equal("#ff6666", data.FamilyColors["tapping"]);
        Assert.Equal("#DC143C", data.Axes.Single(axis => axis.Axis == "speed").Color);
        Assert.Equal("#F04444", data.Axes.Single(axis => axis.Axis == "speed_stamina").Color);
        Assert.Equal("#FF7970", data.Axes.Single(axis => axis.Axis == "finger_control").Color);
        Assert.Equal(3, data.Axes.Select(axis => axis.Color).Distinct().Count());
        Assert.All(data.Axes, axis =>
        {
            SKColor.Parse(axis.Color).ToHsl(out var hue, out _, out _);
            Assert.True(hue <= 10 || hue >= 345);
            Assert.Equal(axis.Color, data.TopRatings.Single(item => item.Axis == axis.Axis).Color);
        });
        var reversed = new SkillChartData(new SkillSummary { Ratings = data.Axes.Reverse()
            .Select(axis => Rating(axis.Axis, axis.Value, axis.Family)).ToList() });
        Assert.All(data.Axes, axis => Assert.Equal(axis.Color, reversed.Axes.Single(item => item.Axis == axis.Axis).Color));
    }

    [Fact]
    public void SkillsetSupportsMaximumDistinctAxisShades()
    {
        var data = new SkillChartData(new SkillSummary
        {
            Ratings = Enumerable.Range(0, SkillChartData.MaximumRatings)
                .Select(i => Rating($"axis_{i}", 50, "aim")).ToList()
        });
        Assert.Equal(SkillChartData.MaximumRatings, data.Axes.Select(axis => axis.Color).Distinct().Count());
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
        Assert.All(data.TopRatings, axis => Assert.Equal(data.Axes.Single(item => item.Axis == axis.Axis).Color, axis.Color));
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
        Assert.True(bitmap.Height >= 949);
        if (count == 60) Assert.True(bitmap.Height > 949);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(12)]
    public void SkillsetLegendUsesOneRowBelowRadarMetrics(int count)
    {
        var skills = new SkillSummary
        {
            Ratings = Enumerable.Range(0, count).Select(i => Rating($"Axis {i}", 50, $"Family {i:D2}")).ToList()
        };
        var chart = new SkillChartData(skills);
        using var bitmap = SKBitmap.Decode(new SkillCardRenderer().Render(skills, new PlayerOverview()));
        using var typeface = SKTypeface.FromFamilyName("DejaVu Sans");
        using var font = new SKFont(typeface, 16);
        var cell = 730f / count;
        var gap = Math.Min(24, cell / 4);
        var widths = Enumerable.Range(0, count).Select(i => Math.Min(font.MeasureText($"Family {i:D2}"), cell - 20 - gap) + 20).ToArray();
        var total = widths.Sum() + (count - 1) * gap;
        var x = 413 - total / 2;
        Assert.InRange(x, 48, 413);
        for (var i = 0; i < count; i++)
        {
            const int y = 951;
            Assert.Equal(SKColor.Parse(chart.FamilyColors[$"Family {i:D2}"]), bitmap.GetPixel((int)x + 5, y - 6));
            Assert.True(x + widths[i] <= 778);
            x += widths[i] + gap;
        }
        Assert.InRange((413 - total / 2 + x - gap) / 2, 412.9f, 413.1f);
        Assert.Equal(SKColor.Parse("#17111d"), bitmap.GetPixel(850, 701));
    }

    [Fact]
    public void RecentPlaysShowNewestThreeAndDistinguishEmptyFromUnavailable()
    {
        var renderer = new SkillCardRenderer();
        var skills = Summary(3);
        var overview = new PlayerOverview();
        var plays = Enumerable.Range(1, 4).Select(i => new RecentPlay
        {
            BeatmapId = i, Artist = $"Artist {i}", Title = $"Song {i}", Version = $"Difficulty {i}",
            EndedAt = new DateTimeOffset(2026, 12, i, 0, 0, 0, TimeSpan.Zero)
        }).ToArray();
        var output = renderer.Render(skills, overview, recentPlays: plays);
        Assert.Equal(output, renderer.Render(skills, overview, recentPlays: plays.Reverse().ToArray()));
        Assert.Equal(output, renderer.Render(skills, overview, recentPlays: plays.Skip(1).ToArray()));
        using var rendered = SKBitmap.Decode(output);
        using var unavailable = SKBitmap.Decode(renderer.Render(skills, overview));
        using var empty = SKBitmap.Decode(renderer.Render(skills, overview, recentPlays: []));
        Assert.Equal(unavailable.Height, rendered.Height);
        Assert.True(RegionDiffers(empty, unavailable, 846, 780, 1426, 810));
        for (var i = 0; i < 3; i++)
        {
            var x = 846 + i * 198;
            const int y = 776;
            Assert.Equal(SKColor.Parse("#2b192b"), rendered.GetPixel(x + 4, y + 40));
            Assert.Equal(SKColor.Parse("#17111d"), rendered.GetPixel(x + 190, y + 40));
            var changed = plays.ToArray();
            var index = 3 - i;
            changed[index] = changed[index] with { Title = "Different Song" };
            using var changedCard = SKBitmap.Decode(renderer.Render(skills, overview, recentPlays: changed));
            Assert.True(RegionDiffers(rendered, changedCard, x + 10, y + 6, x + 176, y + 26));
            Assert.True(y + 200 <= rendered.Height - 24);
            Assert.True(x + 186 <= rendered.Width - 24);
        }
    }

    [Fact]
    public void RecentPlayCardsStayInPlaceWithManySkillsets()
    {
        var skills = new SkillSummary
        {
            Ratings = Enumerable.Range(0, 15).Select(i => Rating($"Axis {i}", 50, $"Family {i}")).ToList()
        };
        var plays = Enumerable.Range(1, 3).Select(i => new RecentPlay
        {
            BeatmapId = i, EndedAt = new DateTimeOffset(2026, 12, i, 0, 0, 0, TimeSpan.Zero)
        }).ToArray();
        using var bitmap = SKBitmap.Decode(new SkillCardRenderer().Render(skills, new PlayerOverview(), recentPlays: plays));
        const int y = 776;
        for (var i = 0; i < 3; i++)
        {
            var x = 846 + i * 198;
            Assert.Equal(SKColor.Parse("#2b192b"), bitmap.GetPixel(x + 4, y + 40));
            Assert.True(y + 200 <= bitmap.Height - 24);
        }
    }

    [Fact]
    public void RecentPlayCardRendersAvailableMetricsAndFailStatus()
    {
        var renderer = new SkillCardRenderer();
        var skills = Summary(3);
        var overview = new PlayerOverview();
        var play = new RecentPlay
        {
            BeatmapId = 12, Artist = "Artist", Title = "Song", Version = "Insane",
            EndedAt = DateTimeOffset.Parse("2026-12-03T12:00:00Z"), Sr = 6.75,
            Accuracy = 0.934583, Pp = 123.45, MaxCombo = 543, Misses = 4,
            Grade = "A", Passed = true, Mods = ["DT", "CL"]
        };
        using var card = SKBitmap.Decode(renderer.Render(skills, overview, recentPlays: [play]));
        void Differs(RecentPlay changed, int left, int top, int right, int bottom)
        {
            using var other = SKBitmap.Decode(renderer.Render(skills, overview, recentPlays: [changed]));
            Assert.True(RegionDiffers(card, other, left, top, right, bottom));
        }
        Differs(play with { Artist = "Other Artist" }, 856, 803, 1022, 822);
        Differs(play with { Version = "Another Difficulty" }, 856, 825, 1022, 844);
        Differs(play with { Sr = 8.25 }, 931, 851, 1022, 870);
        Differs(play with { Accuracy = 0.75 }, 856, 875, 936, 894);
        Differs(play with { Pp = null }, 942, 875, 1022, 894);
        Differs(play with { Passed = false }, 856, 851, 921, 870);
        Differs(play with { Grade = "S" }, 856, 851, 921, 870);
        Differs(play with { MaxCombo = 100 }, 856, 900, 1022, 919);
        Differs(play with { Misses = 0 }, 856, 922, 1022, 941);
        Differs(play with { Mods = [] }, 856, 945, 1022, 964);
        var removedDetails = play with { EndedAt = play.EndedAt!.Value.AddHours(1) };
        Assert.Equal(renderer.Render(skills, overview, recentPlays: [play]), renderer.Render(skills, overview, recentPlays: [removedDetails]));
        using var missing = SKBitmap.Decode(renderer.Render(skills, overview, recentPlays: [new RecentPlay()]));
        Assert.Equal(SKColor.Parse("#2b192b"), missing.GetPixel(850, 816));
        var invalid = play with { Sr = -1, Accuracy = 1.1, Pp = double.NaN, MaxCombo = -1, Misses = -1 };
        var absent = play with { Sr = null, Accuracy = null, Pp = null, MaxCombo = null, Misses = null };
        Assert.Equal(renderer.Render(skills, overview, recentPlays: [absent]), renderer.Render(skills, overview, recentPlays: [invalid]));
    }

    [Fact]
    public void RecentPlayCoversFollowSetIdsAndAreClippedAndDarkened()
    {
        var renderer = new SkillCardRenderer();
        var skills = Summary(3);
        var plays = new[]
        {
            new RecentPlay { SetId = 2, EndedAt = DateTimeOffset.Parse("2026-12-02T00:00:00Z") },
            new RecentPlay { SetId = 1, EndedAt = DateTimeOffset.Parse("2026-12-03T00:00:00Z") },
            new RecentPlay { SetId = 3, EndedAt = DateTimeOffset.Parse("2026-12-01T00:00:00Z") }
        };
        using var red = new SKBitmap(40, 40);
        using var redCanvas = new SKCanvas(red);
        redCanvas.Clear(SKColors.Red);
        using var redImage = SKImage.FromBitmap(red);
        using var redData = redImage.Encode(SKEncodedImageFormat.Png, 100);
        var covers = new Dictionary<long, byte[]> { [1] = redData.ToArray(), [2] = [1, 2, 3] };
        using var rendered = SKBitmap.Decode(renderer.Render(skills, new PlayerOverview(), recentPlays: plays, beatmapCovers: covers));
        using var fallback = SKBitmap.Decode(renderer.Render(skills, new PlayerOverview(), recentPlays: plays));
        var redPixel = rendered.GetPixel(900, 850);
        Assert.True(redPixel.Red > redPixel.Green);
        Assert.InRange(redPixel.Red, 50, 100);
        Assert.NotEqual(fallback.GetPixel(900, 850), redPixel);
        Assert.Equal(fallback.GetPixel(1098, 850), rendered.GetPixel(1098, 850));
        Assert.Equal(fallback.GetPixel(1296, 850), rendered.GetPixel(1296, 850));
        Assert.Equal(fallback.GetPixel(846, 776), rendered.GetPixel(846, 776));
        Assert.Equal(fallback.GetPixel(1038, 850), rendered.GetPixel(1038, 850));
        Assert.NotEqual(fallback.GetPixel(900, 970), rendered.GetPixel(900, 970));
        Assert.Equal(fallback.GetPixel(900, 980), rendered.GetPixel(900, 980));
    }

    [Fact]
    public void RadarPlotsValuesOnFixedScale()
    {
        var renderer = new SkillCardRenderer();
        var skills = new SkillSummary { Ratings = [Rating("Top", 100), Rating("Right", 0), Rating("Bottom", 0), Rating("Left", 0)] };
        using var maximum = SKBitmap.Decode(renderer.Render(skills, new PlayerOverview()));
        var zero = skills with { Ratings = [Rating("Top", 0), Rating("Right", 0), Rating("Bottom", 0), Rating("Left", 0)] };
        using var minimum = SKBitmap.Decode(renderer.Render(zero, new PlayerOverview()));
        Assert.Equal(SKColor.Parse(new SkillChartData(skills).Axes[0].Color), maximum.GetPixel(413, 335));
        Assert.NotEqual(maximum.GetPixel(413, 335), minimum.GetPixel(413, 335));
    }

    [Fact]
    public void VerticalRadarAxisLabelsAreCenteredRatherThanPlacedInSideColumns()
    {
        var renderer = new SkillCardRenderer();
        var skills = new SkillSummary { Ratings = [Rating("upper", 70), Rating("right", 60), Rating("bottom", 50), Rating("left", 40)] };
        using var card = SKBitmap.Decode(renderer.Render(skills, new PlayerOverview()));
        using var changedTop = SKBitmap.Decode(renderer.Render(skills with
        {
            Ratings = [Rating("other_axis", 70), Rating("right", 60), Rating("bottom", 50), Rating("left", 40)]
        }, new PlayerOverview()));
        using var changedBottom = SKBitmap.Decode(renderer.Render(skills with
        {
            Ratings = [Rating("upper", 70), Rating("right", 60), Rating("other_bottom", 50), Rating("left", 40)]
        }, new PlayerOverview()));
        Assert.True(RegionDiffers(card, changedTop, 263, 275, 563, 302));
        Assert.False(RegionDiffers(card, changedTop, 616, 260, 780, 345));
        Assert.True(RegionDiffers(card, changedBottom, 263, 725, 563, 755));
    }

    [Fact]
    public void StandardRadarUsesCanonicalOrderInsteadOfApiRatingOrder()
    {
        string[] names = ["snap_aim", "flow_aim", "wide_angle_aim", "precision", "aim_stamina",
            "speed", "speed_stamina", "finger_control", "density_reading", "slider_control", "accuracy"];
        var ratings = names.Select((name, i) => Rating(name, 70 - i * 3, "aim")).ToList();
        var renderer = new SkillCardRenderer();
        var expected = renderer.Render(new SkillSummary { Ratings = ratings }, new PlayerOverview());
        var reversed = renderer.Render(new SkillSummary { Ratings = ratings.AsEnumerable().Reverse().ToList() }, new PlayerOverview());
        Assert.Equal(expected, reversed);
        using var bitmap = SKBitmap.Decode(expected);
        Assert.Equal(SKColor.Parse("#17111d"), bitmap.GetPixel(610, 304));
    }

    [Fact]
    public void SkillCardKeepsOnlyHeaderOnDistinctBackground()
    {
        using var bitmap = SKBitmap.Decode(new SkillCardRenderer().Render(Summary(3), new PlayerOverview()));
        var background = SKColor.Parse("#17111d");
        Assert.NotEqual(background, bitmap.GetPixel(500, 60));
        Assert.Equal(background, bitmap.GetPixel(30, 180));
        Assert.Equal(background, bitmap.GetPixel(810, 250));
        Assert.Equal(background, bitmap.GetPixel(1400, 250));
        Assert.Equal(background, bitmap.GetPixel(740, 900));
    }

    [Fact]
    public void SkillAndFamilyLabelsAreFormattedOnlyForDisplay()
    {
        var renderer = new SkillCardRenderer();
        var raw = new SkillSummary
        {
            Ratings = [Rating("snap_aim", 70, "fast_aim"), Rating("flow_aim", 60, "fast_aim"), Rating("speed_stamina", 50, "fast_aim")]
        };
        var formatted = new SkillSummary
        {
            Ratings = [Rating("Snap Aim", 70, "Fast Aim"), Rating("Flow Aim", 60, "Fast Aim"), Rating("Speed Stamina", 50, "Fast Aim")]
        };
        var chart = new SkillChartData(raw);
        Assert.Equal("snap_aim", chart.Axes[0].Axis);
        Assert.Equal("fast_aim", chart.Axes[0].Family);
        Assert.Equal(renderer.Render(formatted, new PlayerOverview()), renderer.Render(raw, new PlayerOverview()));
    }

    [Fact]
    public void PopulationAndStrongestDoNotChangeTheCard()
    {
        var renderer = new SkillCardRenderer();
        var skills = Summary(3) with { Overall = 66.06, OverallTopPercent = 8.6 };
        using var strongest = JsonDocument.Parse("\"snap_aim\"");
        Assert.Equal(renderer.Render(skills, new PlayerOverview()), renderer.Render(skills with
        {
            Population = 151447, Strongest = strongest.RootElement.Clone()
        }, new PlayerOverview()));
        using var card = SKBitmap.Decode(renderer.Render(skills, new PlayerOverview()));
        using var changedTop = SKBitmap.Decode(renderer.Render(skills with { OverallTopPercent = 30 }, new PlayerOverview()));
        using var changedScore = SKBitmap.Decode(renderer.Render(skills with { Overall = 20 }, new PlayerOverview()));
        Assert.True(RegionDiffers(card, changedTop, 1020, 245, 1428, 290));
        Assert.False(RegionDiffers(card, changedTop, 846, 225, 1020, 290));
        Assert.True(RegionDiffers(card, changedScore, 846, 225, 1020, 290));
        Assert.False(RegionDiffers(card, changedTop, 846, 180, 1428, 220));
    }

    [Fact]
    public void TinyPercentilesAreShownAsBelowTheSmallestPrintableValue()
    {
        var renderer = new SkillCardRenderer();
        byte[] Card(double top) => renderer.Render(new SkillSummary
        {
            Overall = 90,
            OverallTopPercent = top,
            Ratings = [new SkillRating { Axis = "speed", Value = 90, TopPercent = top }]
        }, new PlayerOverview());

        Assert.Equal(Card(0), Card(0.004));
        Assert.Equal(Card(0), Card(0.0099));
        Assert.NotEqual(Card(0), Card(0.01));
    }

    [Theory]
    [InlineData(0.0, 0.0)]
    [InlineData(100.0, 100.0)]
    [InlineData(null, 8.6)]
    [InlineData(66.06, null)]
    [InlineData(null, null)]
    public void OverallHighlightSupportsBoundaryAndMissingValues(double? overall, double? top)
    {
        var renderer = new SkillCardRenderer();
        var skills = Summary(3) with { Overall = overall, OverallTopPercent = top };
        using var card = SKBitmap.Decode(renderer.Render(skills, new PlayerOverview()));
        using var changed = SKBitmap.Decode(renderer.Render(skills with
        {
            Overall = overall == 50 ? 60 : 50, OverallTopPercent = top == 50 ? 60 : 50
        }, new PlayerOverview()));
        Assert.True(RegionDiffers(card, changed, 846, 225, 1428, 290));
        Assert.False(RegionDiffers(card, changed, 1428, 170, 1480, 330));
        Assert.False(RegionDiffers(card, changed, 846, 330, 1428, 650));
    }

    [Fact]
    public void StarRatingsRenderIconsAndValuesWithoutDuration()
    {
        var renderer = new SkillCardRenderer();
        var baseSkills = Summary(3);
        var preferences = new SkillPreferences { SrComfort = 2.76, SrPeak = 3.83, ArLow = 5, ArHigh = 7.5, LengthS = 111 };
        var filled = baseSkills with { Preferences = preferences };
        using var card = SKBitmap.Decode(renderer.Render(filled, new PlayerOverview()));
        using var empty = SKBitmap.Decode(renderer.Render(baseSkills, new PlayerOverview()));
        Assert.True(CountPink(card, 50, 822, 270, 847) > 20);
        Assert.True(CountPink(card, 300, 822, 525, 847) > 20);
        Assert.Equal(0, CountPink(empty, 50, 822, 525, 847));
        AssertCentered(card, 50, 290, 169.67);
        AssertCentered(card, 300, 525, 413);
        AssertCentered(card, 535, 778, 656.33);
        AssertCentered(empty, 50, 290, 169.67);
        Assert.Equal(renderer.Render(filled, new PlayerOverview()), renderer.Render(
            filled with { Preferences = preferences with { LengthS = 999 } }, new PlayerOverview()));

        using var changedComfort = SKBitmap.Decode(renderer.Render(filled with
        {
            Preferences = preferences with { SrComfort = 9.99 }
        }, new PlayerOverview()));
        using var changedPeak = SKBitmap.Decode(renderer.Render(filled with
        {
            Preferences = preferences with { SrPeak = 9.99 }
        }, new PlayerOverview()));
        Assert.True(RegionDiffers(card, changedComfort, 50, 812, 270, 852));
        Assert.False(RegionDiffers(card, changedComfort, 300, 812, 525, 852));
        Assert.True(RegionDiffers(card, changedPeak, 300, 812, 525, 852));
        Assert.False(RegionDiffers(card, changedPeak, 50, 812, 270, 852));
        Assert.False(RegionDiffers(card, changedComfort, 48, 900, 778, 960));

        using var invalid = SKBitmap.Decode(renderer.Render(filled with
        {
            Preferences = preferences with { SrComfort = -1, SrPeak = double.NaN }
        }, new PlayerOverview()));
        Assert.Equal(0, CountPink(invalid, 50, 822, 525, 847));
    }

    [Fact]
    public void LargeSkillsetLegendDoesNotMoveOrOverlapRadarMetrics()
    {
        var renderer = new SkillCardRenderer();
        var preferences = new SkillPreferences { SrComfort = 6.57, SrPeak = 7.19, ArLow = 9.3, ArHigh = 10.3 };
        var few = Summary(3) with { Preferences = preferences };
        var many = new SkillSummary
        {
            Ratings = Enumerable.Range(0, 15).Select(i => Rating($"Axis {i}", 50, $"Family {i}")).ToList(),
            Preferences = preferences
        };
        using var shortCard = SKBitmap.Decode(renderer.Render(few, new PlayerOverview()));
        using var tallCard = SKBitmap.Decode(renderer.Render(many, new PlayerOverview()));
        Assert.Equal(shortCard.Height, tallCard.Height);
        Assert.False(RegionDiffers(shortCard, tallCard, 24, 780, 802, 852));
        Assert.Equal(SKColor.Parse("#17111d"), tallCard.GetPixel(740, tallCard.Height - 10));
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
            OverallTopPercent = 0.002,
            Population = 45231,
            Strongest = strongest.RootElement.Clone(),
            Ratings =
            [
                new SkillRating { Axis = "snap_aim", Family = "aim", Value = 71, TopPercent = 8.2 },
                new SkillRating { Axis = "flow_aim", Family = "aim", Value = 64, TopPercent = 14.1 },
                new SkillRating { Axis = "wide_angle_aim", Family = "aim", Value = 68, TopPercent = 11.9 },
                new SkillRating { Axis = "precision", Family = "aim", Value = 52, TopPercent = 25.3 },
                new SkillRating { Axis = "aim_stamina", Family = "aim", Value = 61, TopPercent = 17.4 },
                new SkillRating { Axis = "speed", Family = "tapping", Value = 93, TopPercent = 0.004 },
                new SkillRating { Axis = "speed_stamina", Family = "tapping", Value = 79, TopPercent = 2.6 },
                new SkillRating { Axis = "finger_control", Family = "tapping", Value = 66, TopPercent = 12.8 },
                new SkillRating { Axis = "density_reading", Family = "reading", Value = 85, TopPercent = 0.9 },
                new SkillRating { Axis = "slider_control", Family = "tech", Value = 55, TopPercent = 31.5 },
                new SkillRating { Axis = "accuracy", Family = "accuracy", Value = 88, TopPercent = 0.35 }
            ],
            Preferences = new SkillPreferences { SrComfort = 5.7, SrPeak = 7.2, ArLow = 8, ArHigh = 10.3, LengthS = 145 }
        };
        var png = new SkillCardRenderer().Render(skills,
            new PlayerOverview { Username = "Rhythmia Player", GlobalRank = 12345, Pp = 6789.12 });
        using var bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);
        Assert.Equal(1480, bitmap.Width);
        Assert.Equal(1013, bitmap.Height);
        var artifact = Environment.GetEnvironmentVariable("RHYTHMIA_CARD_SMOKE_PATH");
        if (!string.IsNullOrEmpty(artifact))
            File.WriteAllBytes(artifact, png);
    }

    private static bool RegionDiffers(SKBitmap first, SKBitmap second, int left, int top, int right, int bottom)
    {
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
                if (first.GetPixel(x, y) != second.GetPixel(x, y)) return true;
        return false;
    }

    private static int CountPink(SKBitmap bitmap, int left, int top, int right, int bottom)
    {
        var count = 0;
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
                if (bitmap.GetPixel(x, y) == SKColor.Parse("#ff68a5")) count++;
        return count;
    }

    private static void AssertCentered(SKBitmap bitmap, int left, int right, double expectedCenter)
    {
        var background = SKColor.Parse("#17111d");
        var min = right;
        var max = left;
        for (var y = 822; y < 847; y++)
            for (var x = left; x < right; x++)
                if (bitmap.GetPixel(x, y) != background)
                {
                    min = Math.Min(min, x);
                    max = Math.Max(max, x);
                }
        Assert.True(max >= min);
        Assert.InRange((min + max) / 2.0, expectedCenter - 4, expectedCenter + 4);
    }

    private static SkillSummary Summary(int count) => new()
    {
        Ratings = Enumerable.Range(0, count).Select(i => Rating($"Axis {i}", i % 101, $"Family {i % 7}")).ToList()
    };

    private static SkillRating Rating(string axis, double? value, string? family = null) =>
        new() { Axis = axis, Value = value, Family = family };
}
