using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using Rhythmia.Api;
using Rhythmia.Cards;
using Rhythmia.Commands;
using Rhythmia.Configuration;
using Rhythmia.Persistence;
using Rhythmia.Profiles;
using SkiaSharp;

namespace Rhythmia.Tests;

public sealed class InsightCommandTests
{
    private const string Recommendations = """{"user_id":42,"preset":"farm","generated_at":"2026-01-01T00:00:00","items":[{"beatmap_id":10,"variant":"DT","sr":6.5,"title":"t","artist":"a","song":"s","version":"v","creator":"c","predicted":{"success":0.8,"fc_prob":0.5,"est_acc":0.95,"expected_pp":400.4,"pp_gain":12},"reasons":[{"type":"stretch","axis":"flow_aim"}],"value":1}]}""";
    private const string History = """{"user_id":42,"rated_from":"2020-01-01T00:00:00Z","baseline":{"speed":10,"flow_aim":0},"baseline_overall":5,"families":{"speed":"tapping","flow_aim":"aim"},"steps":[{"at":"2021-01-01T00:00:00Z","overall":20,"gains":[{"axis":"speed","before":10,"after":30}]},{"at":"2022-01-01T00:00:00Z","overall":40,"gains":[{"axis":"flow_aim","before":0,"after":50}]}],"evidence_count":2}""";

    [Fact]
    public async Task ClientSendsFiltersAndParsesBothOperations()
    {
        var handler = new ApiTests.StubHandler(request =>
            ApiTests.Json(request.RequestUri!.AbsolutePath.EndsWith("/recommendations") ? Recommendations : History));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);

        var list = await api.GetRecommendationsAsync("player", "farm", 6.5);
        Assert.Equal("?preset=farm&sr_max=6.5", handler.LastUri!.Query);
        Assert.Equal(400.4, list.Items!.Single().Predicted!.ExpectedPp);

        await api.GetRecommendationsAsync("player", mods: "DT", targetAxis: "flow_aim");
        Assert.Equal("?preset=improve&mods=DT&target_axes=flow_aim", handler.LastUri!.Query);

        var history = await api.GetSkillHistoryAsync("player");
        Assert.Equal("/api/v1/players/player/skill-history", handler.LastUri!.AbsolutePath);
        Assert.Equal(30, history.Steps![0].Gains!.Single().After);
    }

    [Theory]
    [InlineData("""{"user_id":42}""")]
    [InlineData("""{"user_id":0,"items":[],"baseline":{},"steps":[]}""")]
    [InlineData("""{"user_id":42,"items":[null],"baseline":{},"steps":[null]}""")]
    [InlineData("""{"user_id":42,"items":[{"beatmap_id":0}],"baseline":{},"steps":[{"gains":[]}]}""")]
    public async Task InvalidResponsesAreRejected(string json)
    {
        using var http = new HttpClient(new ApiTests.StubHandler(_ => ApiTests.Json(json)));
        using var api = new OsuApiClient(http);
        await Assert.ThrowsAsync<ApiException>(() => api.GetRecommendationsAsync("player"));
        await Assert.ThrowsAsync<ApiException>(() => api.GetSkillHistoryAsync("player"));
    }

    [Fact]
    public async Task InvalidFiltersDoNotReachTheApi()
    {
        var handler = new ApiTests.StubHandler(_ => ApiTests.Json(Recommendations));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        await Assert.ThrowsAsync<ApiException>(() => api.GetRecommendationsAsync("player", "other"));
        await Assert.ThrowsAsync<ApiException>(() => api.GetRecommendationsAsync("player", maxStars: 16));
        await Assert.ThrowsAsync<ApiException>(() => api.GetRecommendationsAsync("player", mods: "HD"));
        await Assert.ThrowsAsync<ApiException>(() => api.GetRecommendationsAsync("player", targetAxis: "speed&x=1"));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task NotFoundMentionsFiltersOnlyWhenTheyWereUsed()
    {
        using var http = new HttpClient(new ApiTests.StubHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)));
        using var api = new OsuApiClient(http);
        var plain = await Assert.ThrowsAsync<ApiException>(() => api.GetRecommendationsAsync("player"));
        var filtered = await Assert.ThrowsAsync<ApiException>(() => api.GetRecommendationsAsync("player", mods: "EZ"));
        Assert.Contains("Usuário não encontrado", plain.Message);
        Assert.Contains("filtros", filtered.Message);
    }

    [Fact]
    public void RecommendationFieldsAreBoundedEscapedAndLinked()
    {
        var items = Enumerable.Range(1, 20).Select(id => new Recommendation
        {
            BeatmapId = id, Title = new string('*', 5000), Creator = "@everyone", Variant = "NM"
        }).ToList();
        var embed = new EmbedBuilder().WithTitle("t");
        RecommendationFields.Add(embed, new RecommendationList { UserId = 1, Items = items });
        var built = embed.Build();
        Assert.Equal(RecommendationFields.Maximum, built.Fields.Length);
        Assert.True(built.Length < 6000);
        Assert.Contains("https://osu.ppy.sh/beatmaps/1)", built.Fields[0].Value);
        Assert.Contains("indisponível", built.Fields[0].Value);
        Assert.DoesNotContain("@everyone", built.Fields[0].Value);

        var empty = new EmbedBuilder();
        RecommendationFields.Add(empty, new RecommendationList { UserId = 1, Items = [] });
        Assert.Contains("Nenhum beatmap", empty.Description);
    }

    [Fact]
    public void EvolutionStartsAtBaselineAndRequiresTwoMoments()
    {
        var at = new DateTimeOffset(2021, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var history = new SkillHistory
        {
            UserId = 1, Baseline = new() { ["speed"] = 10 }, BaselineOverall = 5,
            Steps = [new SkillStep { At = at, Overall = 20, Gains = [new SkillGain { Axis = "speed", After = 30 }] }]
        };
        Assert.False(new EvolutionChartData(history).HasEnoughHistory);
        Assert.False(new EvolutionChartData(history with { Steps = [] }).HasEnoughHistory);
        Assert.Throws<ArgumentException>(() => EvolutionCardRenderer.Render("p", new EvolutionChartData(history)));

        history.Steps.Add(new SkillStep { At = at.AddYears(1), Overall = 40, Gains = [new SkillGain { Axis = "speed", After = 200 }] });
        var chart = new EvolutionChartData(history);
        Assert.True(chart.HasEnoughHistory);
        var speed = Assert.Single(chart.Skills);
        Assert.Equal((10d, 30d), (speed.First, speed.Last));
        AssertPng(EvolutionCardRenderer.Render("p", chart));
    }

    [Fact]
    public void ComparisonKeepsMissingValuesAndRenders()
    {
        var first = Skills(("speed", 50), ("flow_aim", 60), ("accuracy", 70));
        var second = Skills(("speed", 40), ("precision", 90));
        var rows = ComparisonCardRenderer.Rows(first, second);
        Assert.Equal(new[] { "flow_aim", "precision", "speed", "accuracy" }, rows.Select(row => row.Axis));
        Assert.Null(rows[0].Second);
        Assert.Null(rows[1].First);
        AssertPng(ComparisonCardRenderer.Render("a", first, "b", second));
        AssertPng(ComparisonCardRenderer.Render("a", new SkillSummary(), "b", new SkillSummary()));
    }

    [Fact]
    public void ComparisonPairDefaultsToTheCaller()
    {
        Assert.Equal((1UL, 2UL), PlayerInsightCommands.ComparisonPair(1, 2, null));
        Assert.Equal((2UL, 3UL), PlayerInsightCommands.ComparisonPair(1, 2, 3));
        Assert.Throws<ProfileSelectionException>(() => PlayerInsightCommands.ComparisonPair(1, 1, null));
        Assert.Throws<ProfileSelectionException>(() => PlayerInsightCommands.ComparisonPair(1, 2, 2));
    }

    [Fact]
    public async Task SlashModuleRegistersOffline()
    {
        using var client = new DiscordSocketClient();
        using var interactions = new InteractionService(client.Rest);
        using var http = new HttpClient();
        using var api = new OsuApiClient(http);
        using var avatars = new AvatarDownloader();
        var store = new ProfileStore(Path.Combine(AppContext.BaseDirectory, "insight-metadata.db"));
        var services = new BotServices(new ProfileService(store, api), api, avatars);
        var module = await interactions.AddModuleAsync<PlayerInsightCommands>(services);
        Assert.Equal(new[] { "comparar", "evolucao", "recomendar" },
            module.SlashCommands.Select(command => command.Name).Order().ToArray());
        Assert.All(module.SlashCommands, command => Assert.Equal(RunMode.Async, command.RunMode));
        var compare = module.SlashCommands.Single(command => command.Name == "comparar");
        Assert.Equal(new[] { ("usuario", true), ("outro", false) },
            compare.Parameters.Select(parameter => (parameter.Name, parameter.IsRequired)).ToArray());
        var recommend = module.SlashCommands.Single(command => command.Name == "recomendar");
        Assert.Equal(new[] { "usuario", "foco", "estrelas_max", "mods", "treinar" }, recommend.Parameters.Select(parameter => parameter.Name));
        Assert.All(recommend.Parameters, parameter => Assert.False(parameter.IsRequired));
    }

    [Fact]
    public async Task AvatarsComeFromTheUserIdWithoutCallingTheApi()
    {
        var requested = new List<string>();
        using var avatars = new AvatarDownloader(new StubHandler(request =>
        {
            requested.Add(request.RequestUri!.AbsoluteUri);
            var content = new ByteArrayContent([1, 2, 3]);
            content.Headers.ContentType = new("image/png");
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = content };
        }));
        Assert.Equal(new byte[] { 1, 2, 3 }, await avatars.DownloadAvatarAsync(42));
        Assert.Null(await avatars.DownloadAvatarAsync(null));
        Assert.Null(await avatars.DownloadAvatarAsync(0));
        Assert.Equal(new[] { "https://a.ppy.sh/42" }, requested);
    }

    [Fact]
    public void ComparisonDrawsEachAvatarOnItsOwnSideAndSurvivesInvalidImages()
    {
        var skills = Skills(("speed", 50), ("flow_aim", 60), ("accuracy", 70));
        using var bitmap = SKBitmap.Decode(ComparisonCardRenderer.Render("a", skills, "b", skills,
            Solid(SKColors.Lime), Solid(SKColors.Yellow)));
        Assert.Equal(SKColors.Lime, bitmap.GetPixel(114, 114));
        Assert.Equal(SKColors.Yellow, bitmap.GetPixel(1480 - 114, 114));
        AssertPng(ComparisonCardRenderer.Render("a", skills, "b", skills, [1, 2, 3], null));
    }

    private static byte[] Solid(SKColor color)
    {
        using var bitmap = new SKBitmap(64, 64);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private static SkillSummary Skills(params (string Axis, double Value)[] ratings) => new()
    {
        Ratings = ratings.Select(r => new SkillRating { Axis = r.Axis, Family = "aim", Value = r.Value }).ToList()
    };

    private static void AssertPng(byte[] png)
    {
        using var bitmap = SKBitmap.Decode(png);
        Assert.NotNull(bitmap);
        Assert.Equal(1480, bitmap.Width);
    }
}
