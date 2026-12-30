using System.Text.Json;
using Rhythmia.Api;
using Rhythmia.Cards;
using SkiaSharp;

namespace Rhythmia.Tests;

public sealed class InformationCardTests
{
    [Fact]
    public void ProfileCardRendersEachFieldAndHandlesMissingValues()
    {
        var empty = new ProfileResponse();
        var baseline = ProfileCardRenderer.Render(empty);
        using (var bitmap = Decode(baseline))
            Assert.Equal(1100, bitmap.Width);
        foreach (var changed in new[]
        {
            empty with { Username = "Jogador" }, empty with { GlobalRank = 12345 }, empty with { Pp = 5432.10 },
            empty with { ComputedAt = DateTimeOffset.Parse("2026-01-02T03:04:00Z") },
            empty with { Demonstrated = Json("{\"speed\": 0.8}") }, empty with { Confidence = Json("{\"speed\": 0.9}") },
            empty with { Traits = Json("{\"specialization\": 0.5}") }, empty with { Traits = Json("{\"versatility\": 0.5}") },
            empty with { Traits = Json("{\"consistency\": 0.5}") }, empty with { Traits = Json("{\"dominant_axes\": [\"speed\"]}") },
            empty with { Traits = Json("{\"evidence_count\": 42}") }
        })
            Assert.NotEqual(baseline, ProfileCardRenderer.Render(changed));
        // Same rows on both sides, so only the values can make a difference.
        var scored = empty with { Demonstrated = Json("{\"speed\": 0.8}"), Confidence = Json("{\"speed\": 0.9}") };
        Assert.NotEqual(ProfileCardRenderer.Render(scored),
            ProfileCardRenderer.Render(scored with { Demonstrated = Json("{\"speed\": 0.4}") }));
        Assert.NotEqual(ProfileCardRenderer.Render(scored),
            ProfileCardRenderer.Render(scored with { Confidence = Json("{\"speed\": 0.4}") }));
    }

    [Fact]
    public void ProfileCardIgnoresTheUnconfirmedAbilityField()
    {
        var profile = new ProfileResponse { Demonstrated = Json("{\"speed\": 0.8}") };

        Assert.Equal(ProfileCardRenderer.Render(profile),
            ProfileCardRenderer.Render(profile with { Ability = Json("{\"speed\": 0.1, \"accuracy\": 0.2}") }));
    }

    [Fact]
    public void ProfileCardTreatsInvalidScoresAsUnavailable()
    {
        byte[] Card(string score, string trait) => ProfileCardRenderer.Render(new ProfileResponse
        {
            Demonstrated = Json($"{{\"speed\": {score}}}"),
            Traits = Json($"{{\"consistency\": {trait}, \"evidence_count\": {trait}}}")
        });

        var unavailable = Card("null", "null");

        Assert.Equal(unavailable, Card("1.5", "-1"));
        Assert.Equal(unavailable, Card("\"0.5\"", "\"0.5\""));
        Assert.Equal(unavailable, Card("1e999", "[1]"));
        Assert.NotEqual(unavailable, Card("0", "null"));
    }

    [Fact]
    public void ProfileCardBoundsUnexpectedAxisCounts()
    {
        var axes = Enumerable.Range(0, 500).ToDictionary(i => $"axis_{i}", _ => 0.5);
        using var card = Decode(ProfileCardRenderer.Render(
            new ProfileResponse { Demonstrated = Json(JsonSerializer.Serialize(axes)) }));
        Assert.InRange(card.Height, 1000, 2000);
    }

    private const string Play = "\"title\":\"T\",\"artist\":\"A\",\"version\":\"V\"";

    [Fact]
    public void OverviewCardShowsEveryFieldItReceives()
    {
        var empty = new PlayerOverview { Summary = Json($"{{\"newest\":{{{Play}}}}}") };
        var baseline = OverviewCardRenderer.Render(empty);
        foreach (var changed in new[]
        {
            empty with { Username = "Jogador" }, empty with { GlobalRank = 1234 }, empty with { Pp = 4567 },
            empty with { CountryCode = "BR" }, empty with { CountryRank = 123 }, empty with { Accuracy = 98.76 },
            empty with { PlayCount = 10000 }
        })
            Assert.NotEqual(baseline, OverviewCardRenderer.Render(changed));
        foreach (var field in new[]
        {
            "\"count\":100", "\"most_used_mod\":\"HD\"", "\"most_used_mod_share\":0.4", "\"sr_median\":5.5", "\"bpm_median\":180",
            "\"bpm_min\":90", "\"bpm_max\":240", "\"length_median_s\":111", "\"pp_max\":400", "\"pp_min\":200"
        })
            Assert.NotEqual(baseline, OverviewCardRenderer.Render(empty with { Summary = Json($"{{{field},\"newest\":{{{Play}}}}}") }));
        foreach (var field in new[]
        {
            "\"sr\":6.1", "\"accuracy\":0.98", "\"pp\":258", "\"max_combo\":1195", "\"misses\":1", "\"mods\":[\"HD\"]",
            "\"grade\":\"A\"", "\"ended_at\":\"2026-12-28T02:43:21Z\""
        })
            Assert.NotEqual(baseline, OverviewCardRenderer.Render(empty with { Summary = Json($"{{\"newest\":{{{Play},{field}}}}}") }));
    }

    [Fact]
    public void OverviewCardAddsTheOldestPlayOnlyWhenItIsAnotherScore()
    {
        static int Height(string newest, string oldest)
        {
            using var bitmap = Decode(OverviewCardRenderer.Render(new PlayerOverview
            {
                Summary = Json($"{{\"newest\":{newest},\"oldest\":{oldest}}}")
            }));
            return bitmap.Height;
        }
        var one = Height("{\"score_id\":1}", "null");
        Assert.Equal(one, Height("{\"score_id\":1}", "{\"score_id\":1}"));
        Assert.True(Height("{\"score_id\":1}", "{\"score_id\":2}") > one);
    }

    [Fact]
    public void OverviewCardDrawsCoversAndHidesTheStableClientMark()
    {
        PlayerOverview With(string mods) => new() { Summary = Json($"{{\"newest\":{{{Play},\"mods\":{mods}}}}}") };
        Assert.Equal(OverviewCardRenderer.Render(With("[]")), OverviewCardRenderer.Render(With("[\"CL\"]")));
        using var cover = new SKBitmap(16, 16);
        cover.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(cover);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        Assert.NotEqual(OverviewCardRenderer.Render(With("[]")), OverviewCardRenderer.Render(With("[]"), newestCover: encoded.ToArray()));
        Assert.Equal(OverviewCardRenderer.Render(With("[]")), OverviewCardRenderer.Render(With("[]"), newestCover: [1, 2, 3]));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("{\"count\": -1, \"most_used_mod\": 5, \"most_used_mod_share\": 2, \"sr_median\": \"x\", \"bpm_median\": null, \"newest\": []}")]
    public void OverviewCardTreatsInvalidSummaryAsUnavailable(string json)
    {
        Assert.Equal(OverviewCardRenderer.Render(new PlayerOverview()),
            OverviewCardRenderer.Render(new PlayerOverview { Summary = Json(json) }));
    }

    [Fact]
    public void OverviewUsesValidAvatarAndFallsBackForInvalidData()
    {
        using var avatar = new SKBitmap(16, 16);
        avatar.Erase(SKColors.LimeGreen);
        using var image = SKImage.FromBitmap(avatar);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        using var valid = Decode(OverviewCardRenderer.Render(new PlayerOverview(), encoded.ToArray()));
        using var invalid = Decode(OverviewCardRenderer.Render(new PlayerOverview(), [1, 2, 3]));
        Assert.Equal(SKColors.LimeGreen, valid.GetPixel(117, 115));
        Assert.NotEqual(SKColors.LimeGreen, invalid.GetPixel(117, 115));
    }

    [Fact]
    public void LongUnicodeAndUnknownJsonShapesRemainRenderable()
    {
        var longText = string.Concat(Enumerable.Repeat("jogador 🎵 e\u0301 ", 200));
        var profile = new ProfileResponse
        {
            Username = longText,
            Demonstrated = Json(JsonSerializer.Serialize(new Dictionary<string, object> { [longText] = longText })),
            Traits = Json("[null, true, {\"nested\": [1, 2, 3]}]")
        };
        using var card = Decode(ProfileCardRenderer.Render(profile));
        Assert.Equal(1100, card.Width);
        using var overview = Decode(OverviewCardRenderer.Render(new PlayerOverview
        {
            Summary = Json(JsonSerializer.Serialize(new
            {
                most_used_mod = longText,
                newest = new { title = longText, artist = longText, version = longText, mods = new[] { longText } }
            }))
        }));
        Assert.Equal(1100, overview.Width);
    }

    [Fact]
    public void CompleteCardsRenderAsPng()
    {
        var profile = ProfileCardRenderer.Render(new ProfileResponse
        {
            Username = "Rhythmia Player", GlobalRank = 12345, Pp = 6789.12,
            ComputedAt = DateTimeOffset.Parse("2026-12-30T03:04:00Z"),
            Demonstrated = Json("""{"snap_aim":0.70,"flow_aim":0.59,"wide_angle_aim":0.71,"precision":0.44,"aim_stamina":0.57,"speed":0.79,"speed_stamina":0.65,"finger_control":0.52,"density_reading":0.73,"slider_control":0.48,"accuracy":0.86}"""),
            Confidence = Json("""{"snap_aim":0.92,"flow_aim":0.71,"wide_angle_aim":0.84,"precision":0.38,"aim_stamina":0.66,"speed":0.95,"speed_stamina":0.77,"finger_control":0.54,"density_reading":0.88,"slider_control":0.41,"accuracy":0.97}"""),
            Traits = Json("""{"specialization":0.34,"versatility":0.72,"consistency":0.81,"dominant_axes":["accuracy","speed","density_reading"],"evidence_count":214}""")
        });
        var overview = OverviewCardRenderer.Render(new PlayerOverview
        {
            Username = "Rhythmia Player", CountryCode = "BR", GlobalRank = 12345,
            CountryRank = 345, Pp = 6789.12, Accuracy = 98.76, PlayCount = 48213,
            Summary = Json("""{"count":100,"most_used_mod":"HDDT","most_used_mod_share":0.43,"bpm_median":222,"bpm_min":160,"bpm_max":285,"sr_median":6.42,"length_median_s":128,"pp_max":412.7,"pp_min":248.3,"newest":{"sr":7.12,"bpm":222,"length_s":131,"accuracy":0.9871,"max_combo":874,"misses":1,"grade":"A","pp":398.4,"title":"Harumachi Clover","artist":"Will Stetson","version":"Fiery's Extreme","mods":["HD","DT"]}}""")
        });
        using var profileBitmap = Decode(profile);
        using var overviewBitmap = Decode(overview);
        Assert.Equal(1100, profileBitmap.Width);
        Assert.Equal(1100, overviewBitmap.Width);
        var directory = Environment.GetEnvironmentVariable("RHYTHMIA_CARD_SMOKE_DIRECTORY");
        if (!string.IsNullOrEmpty(directory))
        {
            File.WriteAllBytes(Path.Combine(directory, "profile.png"), profile);
            File.WriteAllBytes(Path.Combine(directory, "overview.png"), overview);
        }
    }

    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static SKBitmap Decode(byte[] png)
    {
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png.Take(8));
        return SKBitmap.Decode(png) ?? throw new InvalidOperationException("PNG inválido.");
    }
}
