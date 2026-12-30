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
    public void RecommendationButtonsAreBoundedNumberedAndLinkOnlyToOsu()
    {
        var items = Enumerable.Range(1, 20).Select(id => new Recommendation
        {
            BeatmapId = id, Song = new string('*', 5000), Artist = "@everyone", Version = "](https://evil.example)"
        }).ToList();
        var selected = RecommendationCardRenderer.Select(new RecommendationList { UserId = 1, Items = items });
        Assert.Equal(RecommendationCardRenderer.Maximum, selected.Count);
        var buttons = Buttons(selected);
        Assert.Equal(Enumerable.Range(1, 5).Select(id => $"https://osu.ppy.sh/beatmaps/{id}"), buttons.Select(button => button.Url));
        Assert.All(buttons, button => Assert.True(button.Label.Length <= 80));
        Assert.StartsWith("5. ***", buttons[4].Label);
        Assert.Equal("1. Plasma Gun", Buttons([new Recommendation { BeatmapId = 9, Song = "Plasma Gun" }]).Single().Label);
        Assert.Equal("1. Abrir mapa", Buttons([new Recommendation { BeatmapId = 9, Title = "\n" }]).Single().Label);
        Assert.Empty(RecommendationCardRenderer.Select(new RecommendationList { UserId = 1, Items = [] }));
        Assert.Equal("Foco: evoluir · mod DT · até 6,5 estrelas · treinar Flow Aim",
            RecommendationText.Criteria("improve", 6.5, "DT", "flow_aim"));
    }

    [Fact]
    public void RecommendationsPreferTheRequestedSkillAndNeverRepeatAMapset()
    {
        static Recommendation Map(long id, long set, string axis) => new()
        {
            BeatmapId = id, SetId = set, Reasons = [new() { Type = "strength_match", Axis = "speed" }, new() { Type = "stretch", Axis = axis }]
        };
        var list = new RecommendationList
        {
            UserId = 1, Items = [Map(1, 10, "accuracy"), Map(2, 20, "flow_aim"), Map(2, 20, "flow_aim"), Map(3, 30, "accuracy"), Map(4, 40, "flow_aim")]
        };
        Assert.Equal(new long?[] { 2, 4, 1, 3 }, RecommendationCardRenderer.Select(list, "flow_aim").Select(item => item.BeatmapId));
        Assert.Equal(new long?[] { 1, 2, 3, 4 }, RecommendationCardRenderer.Select(list).Select(item => item.BeatmapId));
    }

    [Fact]
    public void RecommendationCardRendersMissingDataAndOnlyRankedMapsAwardPp()
    {
        Assert.True(RecommendationCardRenderer.AwardsPp(new Recommendation { Status = 1 }));
        Assert.All(new int?[] { null, -2, 0, 3, 4 }, status =>
            Assert.False(RecommendationCardRenderer.AwardsPp(new Recommendation { Status = status })));
        Assert.Equal(("1,15x", "DT", "—"), (RecommendationCardRenderer.ModLabel("@1.15"),
            RecommendationCardRenderer.ModLabel("DT"), RecommendationCardRenderer.ModLabel(null)));
        AssertPng(RecommendationCardRenderer.Render("p", "c", [new Recommendation { BeatmapId = 1 }]));
        AssertPng(RecommendationCardRenderer.Render("p", "c", [new Recommendation
        {
            BeatmapId = 1, SetId = 7, Status = 4, Song = new string('x', 500), Reasons = [new() { Type = "stretch", Axis = "unknown" }],
            Predicted = new() { EstAcc = 2, FcProb = double.NaN, ExpectedPp = double.PositiveInfinity }
        }], [1, 2], new Dictionary<long, byte[]> { [7] = [1, 2, 3] }));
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
        var services = new BotServices(new ProfileService(store, api), api, avatars,
            new MapDetailStore(Path.Combine(AppContext.BaseDirectory, "insight-metadata.db")), new UserCooldown(TimeSpan.FromSeconds(30)));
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
        Assert.Equal(SKColors.Yellow, bitmap.GetPixel(1100 - 114, 114));
        Assert.Equal(SKColor.Parse("#f3e7d3"), bitmap.GetPixel(50, 114));
        Assert.Equal(SKColor.Parse("#f3e7d3"), bitmap.GetPixel(1100 - 51, 114));
        AssertPng(ComparisonCardRenderer.Render("a", skills, "b", skills, [1, 2, 3], null));
    }

    [Fact]
    public async Task MapDetailsFollowTheVariantAndFailuresOrDelaysAreSkipped()
    {
        var queries = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var http = new HttpClient(new StubHandler(request =>
        {
            queries.Add(request.RequestUri!.PathAndQuery);
            return request.RequestUri.AbsolutePath.EndsWith("/maps/2")
                ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
                : ApiTests.Json("""{"beatmap_id":1,"bpm":207,"length_s":48.7}""");
        }));
        using var api = new OsuApiClient(http);
        Recommendation[] items = [new() { BeatmapId = 1, Variant = "@1.15" }, new() { BeatmapId = 2 }];
        var detail = Assert.Single(await PlayerInsightCommands.LoadDetailsAsync(api, "player", items));
        Assert.Equal((1L, 48.7, 207d), (detail.Key, detail.Value.LengthS, detail.Value.Bpm));
        Assert.Contains("/api/v1/players/player/maps/1?variant=%401.15", queries);

        using var stalled = new HttpClient(new StalledHandler());
        using var slowApi = new OsuApiClient(stalled);
        Assert.Empty(await PlayerInsightCommands.LoadDetailsAsync(slowApi, "player", items, limit: TimeSpan.FromMilliseconds(50)));
    }

    [Theory]
    [InlineData(99.7, "1:40")]
    [InlineData(48.7, "0:49")]
    [InlineData(3725d, "62:05")]
    [InlineData(0d, null)]
    [InlineData(double.NaN, null)]
    [InlineData(null, null)]
    public void MapLengthIsFormattedAsMinutesAndSeconds(double? seconds, string? expected) =>
        Assert.Equal(expected, RecommendationCardRenderer.Length(seconds));

    private sealed class StalledHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
        }
    }

    private static ButtonComponent[] Buttons(IEnumerable<Recommendation> items) =>
        RecommendationText.Buttons(items).Components.OfType<ActionRowComponent>()
            .SelectMany(row => row.Components).Cast<ButtonComponent>().ToArray();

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
        Assert.Equal(1100, bitmap.Width);
    }
}
