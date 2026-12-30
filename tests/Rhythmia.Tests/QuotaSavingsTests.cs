using System.Net;
using Rhythmia.Api;
using Rhythmia.Commands;
using Rhythmia.Configuration;
using Rhythmia.Persistence;
using TestClock = Rhythmia.Tests.ApiTests.TestClock;
using StubHandler = Rhythmia.Tests.ApiTests.StubHandler;

namespace Rhythmia.Tests;

public sealed class QuotaSavingsTests : IDisposable
{
    private const string Profile = """{"user_id":42,"username":"test"}""";
    private const string History = """{"user_id":42,"baseline":{},"steps":[]}""";
    private const string Recommendations = """{"user_id":42,"items":[]}""";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "rhythmia-quota-" + Guid.NewGuid().ToString("N"));
    private readonly TestClock clock = new();

    [Fact]
    public async Task ExpiredAnswersAreUsedWithTheirAgeOnlyWhileTheQuotaIsExhausted()
    {
        var limited = false;
        using var http = new HttpClient(new StubHandler(_ => limited ? TooMany() : ApiTests.Json(Profile)));
        using var api = new OsuApiClient(http, timeProvider: clock);
        Assert.Null((await api.GetProfileAsync("test")).StaleFor);
        limited = true;
        clock.Advance(TimeSpan.FromMinutes(12));

        var stale = await api.GetProfileAsync("test");
        Assert.Equal((42L, TimeSpan.FromMinutes(12)), (stale.UserId, stale.StaleFor));
        await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("someone else"));

        limited = false;
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Null((await api.GetProfileAsync("test")).StaleFor);

        limited = true;
        clock.Advance(OsuApiClient.StaleLimit);
        await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"));
    }

    [Fact]
    public async Task OtherFailuresDoNotFallBackToExpiredAnswers()
    {
        var failing = false;
        using var http = new HttpClient(new StubHandler(_ =>
            failing ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : ApiTests.Json(Profile)));
        using var api = new OsuApiClient(http, timeProvider: clock);
        await api.GetProfileAsync("test");
        failing = true;
        clock.Advance(TimeSpan.FromMinutes(6));
        await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"));
    }

    [Fact]
    public async Task ExpensiveAnswersAreCachedLonger()
    {
        var handler = new StubHandler(request => ApiTests.Json(
            request.RequestUri!.AbsolutePath.EndsWith("/skill-history") ? History :
            request.RequestUri.AbsolutePath.EndsWith("/recommendations") ? Recommendations : Profile));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http, timeProvider: clock);
        async Task LoadAsync()
        {
            await api.GetProfileAsync("test");
            await api.GetSkillHistoryAsync("test");
            await api.GetRecommendationsAsync("test");
        }
        await LoadAsync();
        Assert.Equal(3, handler.Calls);
        clock.Advance(TimeSpan.FromMinutes(29));
        await LoadAsync();
        Assert.Equal(4, handler.Calls);
        clock.Advance(TimeSpan.FromMinutes(2));
        await api.GetSkillHistoryAsync("test");
        await api.GetRecommendationsAsync("test");
        Assert.Equal(6, handler.Calls);
    }

    [Theory]
    [InlineData(0, "dados de 1 minuto atrás")]
    [InlineData(12, "dados de 12 minutos atrás")]
    [InlineData(65, "dados de 1 hora atrás")]
    [InlineData(150, "dados de 2 horas atrás")]
    public void NoticeShowsTheOldestAge(int minutes, string expected)
    {
        var stale = new SkillSummary { StaleFor = TimeSpan.FromMinutes(minutes) };
        Assert.Contains(expected, DiscordText.StaleNotice(new PlayerOverview(), stale));
        Assert.Equal("", DiscordText.StaleNotice(new PlayerOverview(), null));
    }

    [Fact]
    public async Task MapDetailsAreFetchedOncePerMapAndModForEveryPlayerAndSurviveRestarts()
    {
        var handler = new StubHandler(_ => ApiTests.Json("""{"beatmap_id":1,"bpm":207,"length_s":48.7}"""));
        using var http = new HttpClient(handler);
        Recommendation[] items = [new() { BeatmapId = 1, Variant = "DT" }];
        for (var run = 0; run < 2; run++)
        {
            using var api = new OsuApiClient(http);
            var details = await PlayerInsightCommands.LoadDetailsAsync(api, $"player{run}", items, await StoreAsync());
            Assert.Equal((207d, 48.7), (details[1].Bpm, details[1].LengthS));
        }
        Assert.Equal(1, handler.Calls);

        var store = await StoreAsync();
        Assert.NotNull(await store.GetAsync(1, "dt"));
        Assert.Null(await store.GetAsync(1, null));
        clock.Advance(MapDetailStore.MaxAge + TimeSpan.FromSeconds(1));
        Assert.Null(await store.GetAsync(1, "DT"));
    }

    [Fact]
    public async Task IncompleteDetailsAreNotSavedAndABrokenDatabaseDoesNotBlockTheCard()
    {
        var store = await StoreAsync();
        await store.SaveAsync(1, null, new MapDetail { BeatmapId = 1, Bpm = 200 });
        Assert.Null(await store.GetAsync(1, null));

        using var http = new HttpClient(new StubHandler(_ => ApiTests.Json("""{"beatmap_id":1,"bpm":207,"length_s":48.7}""")));
        using var api = new OsuApiClient(http);
        var withoutTable = new MapDetailStore(Path.Combine(directory, "empty.db"));
        Assert.Single(await PlayerInsightCommands.LoadDetailsAsync(api, "player", [new() { BeatmapId = 1 }], withoutTable));
    }

    [Fact]
    public async Task ExistingRegistrationsSurviveTheNewTable()
    {
        var profiles = new ProfileStore(Path.Combine(directory, "bot.db"));
        await profiles.InitializeAsync();
        await profiles.SaveAsync(7, "player");
        await StoreAsync();
        Assert.Equal("player", await profiles.GetAsync(7));
    }

    [Fact]
    public async Task CoversComeFromDiskAndAvatarsAreRenewedDaily()
    {
        var available = true;
        var handler = new StubHandler(_ => available ? Image() : new HttpResponseMessage(HttpStatusCode.NotFound));
        using var downloads = new AvatarDownloader(handler, Cache());
        await downloads.DownloadBeatmapCoverAsync(5);
        Assert.Equal(new byte[] { 1, 2, 3 }, await downloads.DownloadBeatmapCoverAsync(5));
        Assert.Equal(1, handler.Calls);
        await downloads.DownloadBeatmapBannerAsync(5);
        Assert.Equal(2, handler.Calls);

        await downloads.DownloadAvatarAsync(42);
        await downloads.DownloadAsync("https://a.ppy.sh/42?1700000000.jpeg");
        Assert.Equal(3, handler.Calls);
        clock.Advance(TimeSpan.FromHours(25));
        await downloads.DownloadAvatarAsync(42);
        Assert.Equal(4, handler.Calls);

        available = false;
        clock.Advance(TimeSpan.FromHours(25));
        Assert.Equal(new byte[] { 1, 2, 3 }, await downloads.DownloadAvatarAsync(42));
        Assert.Equal(5, handler.Calls);
        Assert.Null(await downloads.DownloadAvatarAsync(43));
    }

    [Fact]
    public void CleaningRemovesUnusedImagesAndKeepsTheOnesInUseAndForeignFiles()
    {
        var cache = Cache();
        cache.SaveCover(1, "list", [1]);
        cache.SaveCover(2, "list", [2]);
        var foreign = Path.Combine(directory, "covers", "notes.txt");
        File.WriteAllText(foreign, "keep");
        File.SetLastWriteTimeUtc(foreign, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        clock.Advance(TimeSpan.FromDays(40));
        Assert.NotNull(cache.ReadCover(1, "list"));
        clock.Advance(TimeSpan.FromDays(30));

        Assert.Equal(1, cache.Clean());
        Assert.NotNull(cache.ReadCover(1, "list"));
        Assert.Null(cache.ReadCover(2, "list"));
        Assert.True(File.Exists(foreign));
    }

    [Fact]
    public void CleaningAboveTheSizeLimitStartsWithTheLeastRecentlyUsed()
    {
        var cache = Cache(maxBytes: 200);
        for (var id = 1; id <= 3; id++)
        {
            cache.SaveCover(id, "list", new byte[100]);
            clock.Advance(TimeSpan.FromMinutes(1));
        }
        cache.ReadCover(1, "list");
        Assert.Equal(1, cache.Clean());
        Assert.Null(cache.ReadCover(2, "list"));
        Assert.NotNull(cache.ReadCover(1, "list"));
        Assert.NotNull(cache.ReadCover(3, "list"));
    }

    [Fact]
    public void CleaningWithoutAnyImageDoesNothing() => Assert.Equal(0, Cache().Clean());

    [Fact]
    public void CooldownIsPerPersonAndCanBeReset()
    {
        var cooldown = new UserCooldown(TimeSpan.FromSeconds(30), clock);
        Assert.Null(cooldown.Start(1));
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(TimeSpan.FromSeconds(20), cooldown.Start(1));
        Assert.Null(cooldown.Start(2));
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Null(cooldown.Start(1));
        cooldown.Reset(1);
        Assert.Null(cooldown.Start(1));
    }

    [Fact]
    public void ImageSettingsHaveDefaultsAndRejectInvalidValues()
    {
        Directory.CreateDirectory(directory);
        BotSettings Load(string? days) => BotSettings.FromAppSettings(directory,
            name => name switch { "DISCORD_TOKEN" => "test-token", "IMAGE_CACHE_DAYS" => days, _ => null });
        Assert.Equal((TimeSpan.FromDays(60), 2048L * 1024 * 1024),
            (Load(null).ImageCacheMaxUnused, Load(null).ImageCacheMaxBytes));
        Assert.Equal(TimeSpan.FromDays(7), Load("7").ImageCacheMaxUnused);
        Assert.Throws<InvalidOperationException>(() => Load("0"));
    }

    private ImageCache Cache(long maxBytes = 1024) => new(directory, TimeSpan.FromDays(60), maxBytes, clock);

    private async Task<MapDetailStore> StoreAsync()
    {
        var store = new MapDetailStore(Path.Combine(directory, "bot.db"), clock);
        await store.InitializeAsync();
        return store;
    }

    private static HttpResponseMessage TooMany()
    {
        var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        response.Headers.RetryAfter = new(TimeSpan.FromSeconds(60));
        return response;
    }

    private static HttpResponseMessage Image()
    {
        var content = new ByteArrayContent([1, 2, 3]);
        content.Headers.ContentType = new("image/jpeg");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
