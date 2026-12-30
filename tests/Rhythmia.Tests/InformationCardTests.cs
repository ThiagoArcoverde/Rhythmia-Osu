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
        var renderer = new SkillCardRenderer();
        var empty = new ProfileResponse();
        using var baseline = Decode(renderer.RenderProfile(empty));
        Assert.Equal(1480, baseline.Width);
        Assert.Equal(920, baseline.Height);

        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Username = "Jogador" }), 40, 40, 1000, 90);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { GlobalRank = 12345, Pp = 5432.10 }), 40, 100, 900, 130);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { ComputedAt = DateTimeOffset.Parse("2026-01-02T03:04:00Z") }), 1000, 222, 1450, 242);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Demonstrated = Json("{\"speed\": 0.8}") }), 260, 283, 760, 301);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Confidence = Json("{\"speed\": 0.9}") }), 860, 280, 945, 306);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Traits = Json("{\"specialization\": 0.5}") }), 1000, 270, 1128, 400);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Traits = Json("{\"versatility\": 0.5}") }), 1152, 270, 1280, 400);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Traits = Json("{\"consistency\": 0.5}") }), 1304, 270, 1432, 400);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Traits = Json("{\"dominant_axes\": [\"speed\"]}") }), 1000, 528, 1440, 580);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Traits = Json("{\"evidence_count\": 42}") }), 1000, 770, 1440, 830);
    }

    [Fact]
    public void ProfileCardIgnoresTheUnconfirmedAbilityField()
    {
        var renderer = new SkillCardRenderer();
        var profile = new ProfileResponse { Demonstrated = Json("{\"speed\": 0.8}") };

        Assert.Equal(renderer.RenderProfile(profile),
            renderer.RenderProfile(profile with { Ability = Json("{\"speed\": 0.1, \"accuracy\": 0.2}") }));
    }

    [Fact]
    public void ProfileCardTreatsInvalidScoresAsUnavailable()
    {
        var renderer = new SkillCardRenderer();
        byte[] Card(string score, string trait) => renderer.RenderProfile(new ProfileResponse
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
        using var card = Decode(new SkillCardRenderer().RenderProfile(
            new ProfileResponse { Demonstrated = Json(JsonSerializer.Serialize(axes)) }));
        Assert.Equal(280 + 24 * 56 + 40, card.Height);
    }

    [Fact]
    public void OverviewCardRendersEachStatisticAndSummary()
    {
        var renderer = new SkillCardRenderer();
        var empty = new PlayerOverview();
        using var baseline = Decode(renderer.RenderOverview(empty, [1, 2, 3]));
        Assert.Equal(1480, baseline.Width);
        Assert.Equal(930, baseline.Height);

        void Changes(PlayerOverview changed, int left, int top, int right, int bottom) =>
            AssertRegionChanges(baseline, renderer.RenderOverview(changed), left, top, right, bottom);
        PlayerOverview Summary(string json) => empty with { Summary = Json(json) };

        Changes(empty with { Username = "Jogador" }, 150, 40, 1000, 90);
        Changes(empty with { GlobalRank = 1234, Pp = 4567 }, 150, 100, 900, 130);
        Changes(empty with { CountryCode = "BR" }, 24, 210, 382, 250);
        Changes(empty with { CountryRank = 123 }, 382, 210, 740, 250);
        Changes(empty with { Accuracy = 98.76 }, 740, 210, 1098, 250);
        Changes(empty with { PlayCount = 10000 }, 1098, 210, 1456, 250);
        Changes(Summary("{\"count\": 100}"), 48, 385, 500, 430);
        Changes(Summary("{\"most_used_mod\": \"HD\"}"), 520, 385, 970, 430);
        Changes(Summary("{\"most_used_mod_share\": 0.4}"), 520, 438, 970, 470);
        Changes(Summary("{\"sr_median\": 5.5}"), 992, 385, 1440, 430);
        Changes(Summary("{\"bpm_median\": 180}"), 48, 520, 500, 566);
        Changes(Summary("{\"bpm_min\": 90, \"bpm_max\": 240}"), 48, 574, 500, 595);
        Changes(Summary("{\"length_median_s\": 111}"), 520, 520, 970, 566);
        Changes(Summary("{\"pp_max\": 400}"), 992, 520, 1440, 566);
        Changes(Summary("{\"pp_min\": 200}"), 992, 574, 1440, 595);
        Changes(Summary("{\"newest\": {\"title\": \"Song\"}}"), 60, 700, 1420, 890);
    }

    [Fact]
    public void OverviewCardShowsNewestPlayDetailsAndCover()
    {
        var renderer = new SkillCardRenderer();
        PlayerOverview With(string newest) => new() { Summary = Json($"{{\"newest\": {{{newest}}}}}") };
        using var bare = Decode(renderer.RenderOverview(With("")));
        foreach (var (field, left, top, right, bottom) in new[]
        {
            ("\"sr\": 6.1", 76, 855, 246, 882), ("\"accuracy\": 0.98", 260, 855, 430, 882),
            ("\"pp\": 258", 444, 855, 614, 882), ("\"max_combo\": 1195", 628, 855, 798, 882),
            ("\"misses\": 1", 812, 855, 982, 882), ("\"bpm\": 184", 996, 855, 1166, 882),
            ("\"length_s\": 248", 1180, 855, 1350, 882), ("\"grade\": \"A\"", 1240, 710, 1410, 785)
        })
            AssertRegionChanges(bare, renderer.RenderOverview(With(field)), left, top, right, bottom);

        using var cover = new SKBitmap(16, 16);
        cover.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(cover);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        AssertRegionChanges(bare, renderer.RenderOverview(With(""), newestCover: encoded.ToArray()), 60, 700, 1420, 890);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("{\"count\": -1, \"most_used_mod\": 5, \"most_used_mod_share\": 2, \"sr_median\": \"x\", \"bpm_median\": null, \"newest\": []}")]
    public void OverviewCardTreatsInvalidSummaryAsUnavailable(string json)
    {
        var renderer = new SkillCardRenderer();
        Assert.Equal(renderer.RenderOverview(new PlayerOverview()),
            renderer.RenderOverview(new PlayerOverview { Summary = Json(json) }));
    }

    [Fact]
    public void OverviewUsesValidAvatarAndFallsBackForInvalidData()
    {
        using var avatar = new SKBitmap(16, 16);
        avatar.Erase(SKColors.LimeGreen);
        using var image = SKImage.FromBitmap(avatar);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        var renderer = new SkillCardRenderer();
        using var valid = Decode(renderer.RenderOverview(new PlayerOverview(), encoded.ToArray()));
        using var invalid = Decode(renderer.RenderOverview(new PlayerOverview(), [1, 2, 3]));
        Assert.Equal(SKColors.LimeGreen, valid.GetPixel(88, 86));
        Assert.NotEqual(SKColors.LimeGreen, invalid.GetPixel(88, 86));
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
        using var card = Decode(new SkillCardRenderer().RenderProfile(profile));
        Assert.Equal(920, card.Height);
        using var overview = Decode(new SkillCardRenderer().RenderOverview(new PlayerOverview
        {
            Summary = Json(JsonSerializer.Serialize(new
            {
                most_used_mod = longText,
                newest = new { title = longText, artist = longText, version = longText, mods = new[] { longText } }
            }))
        }));
        Assert.Equal(930, overview.Height);
    }

    [Fact]
    public void CompleteCardsRenderAsPng()
    {
        var renderer = new SkillCardRenderer();
        var profile = renderer.RenderProfile(new ProfileResponse
        {
            Username = "Rhythmia Player", GlobalRank = 12345, Pp = 6789.12,
            ComputedAt = DateTimeOffset.Parse("2026-12-30T03:04:00Z"),
            Demonstrated = Json("""{"snap_aim":0.70,"flow_aim":0.59,"wide_angle_aim":0.71,"precision":0.44,"aim_stamina":0.57,"speed":0.79,"speed_stamina":0.65,"finger_control":0.52,"density_reading":0.73,"slider_control":0.48,"accuracy":0.86}"""),
            Confidence = Json("""{"snap_aim":0.92,"flow_aim":0.71,"wide_angle_aim":0.84,"precision":0.38,"aim_stamina":0.66,"speed":0.95,"speed_stamina":0.77,"finger_control":0.54,"density_reading":0.88,"slider_control":0.41,"accuracy":0.97}"""),
            Traits = Json("""{"specialization":0.34,"versatility":0.72,"consistency":0.81,"dominant_axes":["accuracy","speed","density_reading"],"evidence_count":214}""")
        });
        var overview = renderer.RenderOverview(new PlayerOverview
        {
            Username = "Rhythmia Player", CountryCode = "BR", GlobalRank = 12345,
            CountryRank = 345, Pp = 6789.12, Accuracy = 98.76, PlayCount = 48213,
            Summary = Json("""{"count":100,"most_used_mod":"HDDT","most_used_mod_share":0.43,"bpm_median":222,"bpm_min":160,"bpm_max":285,"sr_median":6.42,"length_median_s":128,"pp_max":412.7,"pp_min":248.3,"newest":{"sr":7.12,"bpm":222,"length_s":131,"accuracy":0.9871,"max_combo":874,"misses":1,"grade":"A","pp":398.4,"title":"Harumachi Clover","artist":"Will Stetson","version":"Fiery's Extreme","mods":["HD","DT"]}}""")
        });
        using var profileBitmap = Decode(profile);
        using var overviewBitmap = Decode(overview);
        Assert.Equal(1480, profileBitmap.Width);
        Assert.Equal(1480, overviewBitmap.Width);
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

    private static void AssertRegionChanges(SKBitmap baseline, byte[] png, int left, int top, int right, int bottom)
    {
        using var actual = Decode(png);
        var changed = false;
        for (var y = top; y < bottom && !changed; y++)
            for (var x = left; x < right; x++)
                if (baseline.GetPixel(x, y) != actual.GetPixel(x, y))
                {
                    changed = true;
                    break;
                }
        Assert.True(changed, "O campo não alterou a região esperada do cartão.");
    }
}
