using System.Text.Json;
using Rhythmia.Api;
using Rhythmia.Cards;
using Rhythmia.Commands;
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
        Assert.Equal(900, baseline.Height);

        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Username = "Jogador" }), 150, 40, 1000, 130);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { GlobalRank = 12345 }), 24, 170, 490, 280);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Pp = 5432.10 }), 500, 170, 960, 280);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { ComputedAt = DateTimeOffset.Parse("2026-01-02T03:04:00Z") }), 980, 170, 1450, 280);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Ability = Json("{\"aim\": 80}") }), 24, 300, 730, 566);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Confidence = Json("{\"confidence\": 0.9}") }), 740, 300, 1450, 566);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Demonstrated = Json("[1, 2, 3]") }), 24, 584, 730, 850);
        AssertRegionChanges(baseline, renderer.RenderProfile(empty with { Traits = Json("[\"reading\"]") }), 740, 584, 1450, 850);
    }

    [Fact]
    public void OverviewCardRendersEachStatisticAndSummary()
    {
        var renderer = new SkillCardRenderer();
        var empty = new PlayerOverview();
        using var baseline = Decode(renderer.RenderOverview(empty, [1, 2, 3]));
        Assert.Equal(1480, baseline.Width);
        Assert.Equal(900, baseline.Height);

        AssertRegionChanges(baseline, renderer.RenderOverview(empty with { Username = "Jogador" }), 150, 40, 1000, 130);
        AssertRegionChanges(baseline, renderer.RenderOverview(empty with { CountryCode = "BR" }), 24, 170, 250, 280);
        AssertRegionChanges(baseline, renderer.RenderOverview(empty with { GlobalRank = 1234 }), 270, 170, 490, 280);
        AssertRegionChanges(baseline, renderer.RenderOverview(empty with { CountryRank = 123 }), 500, 170, 730, 280);
        AssertRegionChanges(baseline, renderer.RenderOverview(empty with { Pp = 4567 }), 740, 170, 960, 280);
        AssertRegionChanges(baseline, renderer.RenderOverview(empty with { Accuracy = 98.76 }), 980, 170, 1200, 280);
        AssertRegionChanges(baseline, renderer.RenderOverview(empty with { PlayCount = 10000 }), 1220, 170, 1450, 280);
        AssertRegionChanges(baseline, renderer.RenderOverview(empty with { Summary = Json("{\"best\": [1, 2]}") }), 24, 300, 1450, 850);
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
            Ability = Json(JsonSerializer.Serialize(new { unknown_field = longText })),
            Traits = Json("[null, true, {\"nested\": [1, 2, 3]}]")
        };
        using var card = Decode(new SkillCardRenderer().RenderProfile(profile));
        Assert.Equal(900, card.Height);
        Assert.Contains("unknown_field", DiscordText.PlainFacts(profile.Ability));
        Assert.DoesNotContain("unknown\\_field", DiscordText.PlainFacts(profile.Ability));
    }

    [Fact]
    public void CompleteCardsRenderAsPng()
    {
        var renderer = new SkillCardRenderer();
        var profile = renderer.RenderProfile(new ProfileResponse
        {
            Username = "Rhythmia Player", GlobalRank = 12345, Pp = 6789.12,
            ComputedAt = DateTimeOffset.Parse("2026-01-02T03:04:00Z"),
            Ability = Json("{\"aim\": 82, \"speed\": 75, \"reading\": 91}"),
            Confidence = Json("{\"level\": \"alta\", \"samples\": 245}"),
            Demonstrated = Json("{\"peak\": 93, \"consistency\": 80}"),
            Traits = Json("[\"precisão\", \"ritmo\", \"leitura\"]")
        });
        var overview = renderer.RenderOverview(new PlayerOverview
        {
            Username = "Rhythmia Player", CountryCode = "BR", GlobalRank = 12345,
            CountryRank = 345, Pp = 6789.12, Accuracy = 98.76, PlayCount = 12345,
            Summary = Json("{\"best\": \"Precision\", \"recent\": \"Strong performance\"}")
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
