using System.Net;
using System.Text;
using Rhythmia.Api;

namespace Rhythmia.Tests;

public sealed class ApiTests
{
    private const string Profile = """{"user_id":42,"username":"Nome + / 日本","ability":{"aim":70},"confidence":{"aim":0.8},"demonstrated":null,"traits":["consistente"]}""";

    [Fact]
    public async Task EscapesNamesSendsOptionalKeyAndCaches()
    {
        var clock = new TestClock();
        var handler = new StubHandler(_ => Json(Profile));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http, "test-only-placeholder", TimeSpan.FromSeconds(30), clock);
        var result = await api.GetProfileAsync("Nome + / 日本");
        await api.GetProfileAsync("Nome + / 日本");
        Assert.Equal(1, handler.Calls);
        Assert.Equal("/api/v1/players/Nome%20%2B%20%2F%20%E6%97%A5%E6%9C%AC", handler.LastUri!.AbsolutePath);
        Assert.Equal("test-only-placeholder", handler.LastKey);
        Assert.Equal(42, result.UserId);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, result.Demonstrated.ValueKind);
        clock.Advance(TimeSpan.FromSeconds(31));
        await api.GetProfileAsync("Nome + / 日本");
        Assert.Equal(2, handler.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "não encontrado")]
    [InlineData(HttpStatusCode.Accepted, "ainda não")]
    [InlineData(HttpStatusCode.NoContent, "ainda não")]
    [InlineData(HttpStatusCode.Unauthorized, "recusou")]
    [InlineData(HttpStatusCode.InternalServerError, "Não foi possível")]
    public async Task ErrorsAreNotSuccessOrCached(HttpStatusCode status, string message)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(status));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        Assert.Contains(message, (await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"))).Message);
        await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"));
        Assert.Equal(2, handler.Calls);
        Assert.Null(handler.LastKey);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"detail":"not ready"}""")]
    [InlineData("""{"user_id":42,"username":"test","pp":"broken"}""")]
    [InlineData("""{"user_id":42,"username":"invalid\nname"}""")]
    public async Task RejectsInvalidResponses(string json)
    {
        using var http = new HttpClient(new StubHandler(_ => Json(json)));
        using var api = new OsuApiClient(http);
        Assert.Contains("inválida", (await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"))).Message);
    }

    [Fact]
    public async Task InvalidCanonicalNameCannotBecomeAnUnqueryableRegistration()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new { user_id = 42, username = new string('x', 101) });
        using var http = new HttpClient(new StubHandler(_ => Json(json)));
        using var api = new OsuApiClient(http);
        await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"));
    }

    [Fact]
    public async Task OptionalFieldsRemainMissing()
    {
        using var http = new HttpClient(new StubHandler(_ => Json("""{"ratings":[{"axis":"aim","family":"aim","value":77}],"preferences":{"sr_comfort":null}}""")));
        using var api = new OsuApiClient(http);
        var skills = await api.GetSkillsAsync("test");
        Assert.Null(skills.Overall);
        Assert.Null(skills.Ratings![0].TopPercent);
        Assert.Null(skills.Preferences!.SrComfort);
    }

    [Fact]
    public async Task ParsesRatingsAndStarPreferencesFromApiResponse()
    {
        using var http = new HttpClient(new StubHandler(_ => Json("""
            {"ratings":[{"axis":"density_reading","family":"reading","value":54.43,"top_percent":0.8,"confidence":0.099},
                        {"axis":"precision","family":"aim","value":23.25},
                        {"axis":"finger_control","family":"tapping","value":15.1}],
             "preferences":{"sr_comfort":2.76,"sr_peak":3.83,"ar_low":5.0,"ar_high":7.5,"length_s":111.0}}
            """)));
        using var api = new OsuApiClient(http);
        var skills = await api.GetSkillsAsync("test");
        var chart = new Rhythmia.Cards.SkillChartData(skills);
        Assert.Equal(new double[] { 54.43, 23.25, 15.1 }, chart.Axes.Select(axis => axis.Value));
        Assert.True(chart.HasRadar);
        Assert.Equal(2.76, skills.Preferences!.SrComfort);
        Assert.Equal(3.83, skills.Preferences.SrPeak);
    }

    [Fact]
    public async Task RecentPlaysAreReadFromDedicatedEndpointAndCached()
    {
        var handler = new StubHandler(_ => Json("""
            {"user_id":42,"items":[{"beatmap_id":12,"set_id":1129819,"title":"Song","artist":"Artist","version":"Insane","sr":6.75,"accuracy":0.934583,"pp":123.45,"max_combo":543,"misses":4,"grade":"A","passed":false,"mods":["DT","CL"],"ended_at":"2026-12-03T12:00:00Z"},{"beatmap_id":13,"ended_at":"2026-12-03T11:00:00Z"}]}
            """));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        var result = await api.GetRecentPlaysAsync("Nome + / 日本");
        await api.GetRecentPlaysAsync("Nome + / 日本");
        Assert.Equal("/api/v1/players/Nome%20%2B%20%2F%20%E6%97%A5%E6%9C%AC/recent-plays", handler.LastUri!.AbsolutePath);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(2, result.Items!.Count);
        var play = result.Items[0];
        Assert.Equal(12, play.BeatmapId);
        Assert.Equal(1129819, play.SetId);
        Assert.Equal("Song", play.Title);
        Assert.Equal("Artist", play.Artist);
        Assert.Equal("Insane", play.Version);
        Assert.Equal(6.75, play.Sr);
        Assert.Equal(0.934583, play.Accuracy);
        Assert.Equal(123.45, play.Pp);
        Assert.Equal(543, play.MaxCombo);
        Assert.Equal(4, play.Misses);
        Assert.Equal("A", play.Grade);
        Assert.False(play.Passed);
        Assert.Equal(new[] { "DT", "CL" }, play.Mods);
        Assert.Equal(DateTimeOffset.Parse("2026-12-03T12:00:00Z"), play.EndedAt);
        var missing = result.Items[1];
        Assert.Null(missing.SetId);
        Assert.Null(missing.Sr);
        Assert.Null(missing.Accuracy);
        Assert.Null(missing.Pp);
        Assert.Null(missing.MaxCombo);
        Assert.Null(missing.Misses);
        Assert.Null(missing.Passed);
        Assert.Null(missing.Grade);
        Assert.Null(missing.Mods);
    }

    [Theory]
    [InlineData("{\"user_id\":42,\"items\":[]}", true)]
    [InlineData("{\"user_id\":42}", false)]
    [InlineData("{\"items\":[]}", false)]
    [InlineData("{\"user_id\":42,\"items\":[{}]}", false)]
    [InlineData("{\"user_id\":42,\"items\":[null]}", false)]
    public async Task RecentPlayResponseRequiresValidIdentityAndItems(string json, bool valid)
    {
        using var http = new HttpClient(new StubHandler(_ => Json(json)));
        using var api = new OsuApiClient(http);
        if (valid) Assert.Empty((await api.GetRecentPlaysAsync("test")).Items!);
        else await Assert.ThrowsAsync<ApiException>(() => api.GetRecentPlaysAsync("test"));
    }

    [Fact]
    public async Task RespectsRetryAfterAndDoesNotRetryAutomatically()
    {
        var clock = new TestClock();
        var handler = new StubHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(90));
            return response;
        });
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http, timeProvider: clock);
        var error = await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"));
        Assert.Equal(TimeSpan.FromSeconds(90), error.RetryAfter);
        await Assert.ThrowsAsync<ApiException>(() => api.GetSkillsAsync("other"));
        Assert.Equal(1, handler.Calls);
        clock.Advance(TimeSpan.FromSeconds(91));
        await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"));
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task RespectsExhaustedQuotaButAllowsCachedData()
    {
        var clock = new TestClock();
        var handler = new StubHandler(_ =>
        {
            var response = Json(Profile);
            response.Headers.Add("X-RateLimit-Limit", "100");
            response.Headers.Add("X-RateLimit-Remaining", "0");
            response.Headers.Add("X-RateLimit-Reset", clock.GetUtcNow().AddSeconds(60).ToUnixTimeSeconds().ToString());
            return response;
        });
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http, timeProvider: clock);
        await api.GetProfileAsync("test");
        await api.GetProfileAsync("test");
        await Assert.ThrowsAsync<ApiException>(() => api.GetSkillsAsync("test"));
        Assert.Equal(1, handler.Calls);
        Assert.Equal(100, api.RateLimit);
        Assert.Equal(0, api.RateLimitRemaining);
        clock.Advance(TimeSpan.FromSeconds(61));
        await api.GetOverviewAsync("test");
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task SupportsHttpDateRetryAfterAndLimitsContractWithoutInventingFields()
    {
        var clock = new TestClock();
        using var http = new HttpClient(new StubHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/limits"))
                return Json("""{"costs":{"profile":2},"quota":100}""");
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(clock.GetUtcNow().AddSeconds(45));
            return response;
        }));
        using var api = new OsuApiClient(http, timeProvider: clock);
        var limits = await api.GetLimitsAsync();
        Assert.Equal(2, limits.GetProperty("costs").GetProperty("profile").GetInt32());
        Assert.Equal(TimeSpan.FromSeconds(45), (await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"))).RetryAfter);
    }

    [Fact]
    public async Task ExhaustedQuotaResetIsNotShortenedByRetryAfter()
    {
        var clock = new TestClock();
        using var http = new HttpClient(new StubHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(30));
            response.Headers.Add("X-RateLimit-Remaining", "0");
            response.Headers.Add("X-RateLimit-Reset", clock.GetUtcNow().AddSeconds(90).ToUnixTimeSeconds().ToString());
            return response;
        }));
        using var api = new OsuApiClient(http, timeProvider: clock);
        Assert.Equal(TimeSpan.FromSeconds(90), (await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"))).RetryAfter);
    }

    [Fact]
    public async Task SimultaneousRequestsForSameProfileShareCache()
    {
        var handler = new StubHandler(_ => Json(Profile));
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => api.GetProfileAsync("test")));
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectsInvalidSkillsAndOverview(bool skills)
    {
        using var http = new HttpClient(new StubHandler(_ => Json("""{"detail":"unavailable"}""")));
        using var api = new OsuApiClient(http);
        await Assert.ThrowsAsync<ApiException>(async () =>
        {
            if (skills) await api.GetSkillsAsync("test");
            else await api.GetOverviewAsync("test");
        });
    }

    [Fact]
    public async Task RejectsOversizedResponse()
    {
        using var http = new HttpClient(new StubHandler(_ => Json(new string('x', 2 * 1024 * 1024 + 1))));
        using var api = new OsuApiClient(http);
        Assert.Contains("inválida", (await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"))).Message);
    }

    [Theory]
    [InlineData(false, "conectar")]
    [InlineData(true, "demorou")]
    public async Task NetworkAndTimeoutErrorsAreClear(bool timeout, string message)
    {
        using var http = new HttpClient(new StubHandler(_ => throw (timeout
            ? new TaskCanceledException()
            : new HttpRequestException("sensitive upstream text"))));
        using var api = new OsuApiClient(http);
        var error = await Assert.ThrowsAsync<ApiException>(() => api.GetProfileAsync("test"));
        Assert.Contains(message, error.Message);
        Assert.DoesNotContain("sensitive", error.Message);
    }

    [Fact]
    public async Task DifferentPathsRunConcurrentlyUpToTheLimit()
    {
        var handler = new GatedHandler();
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        var tasks = Enumerable.Range(0, 7).Select(i => api.GetProfileAsync($"player{i}")).ToArray();
        Assert.Equal(6, handler.Requests.Count);
        handler.Requests[0].Respond(Json(Profile));
        await handler.WaitForRequestsAsync(7);
        foreach (var request in handler.Requests.Skip(1))
            request.Respond(Json(Profile));
        await Task.WhenAll(tasks);
    }

    [Fact]
    public async Task SamePathSharesOneRequestAndCancellingOneCallerKeepsIt()
    {
        var handler = new GatedHandler();
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        using var cancellation = new CancellationTokenSource();
        var cancelled = api.GetProfileAsync("test", cancellation.Token);
        var waiting = api.GetProfileAsync("test");
        var request = Assert.Single(handler.Requests);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.False(request.Token.IsCancellationRequested);
        request.Respond(Json(Profile));
        Assert.Equal(42, (await waiting).UserId);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task RequestIsAbortedWhenEveryCallerCancelsAndCanBeMadeAgain()
    {
        var handler = new GatedHandler();
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        using var cancellation = new CancellationTokenSource();
        var cancelled = api.GetProfileAsync("test", cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.True(handler.Requests[0].Token.IsCancellationRequested);
        var again = api.GetProfileAsync("test");
        await handler.WaitForRequestsAsync(2);
        handler.Requests[1].Respond(Json(Profile));
        Assert.Equal(42, (await again).UserId);
    }

    [Fact]
    public async Task QueuedRequestsRespectQuotaExhaustedWhileWaiting()
    {
        var handler = new GatedHandler();
        using var http = new HttpClient(handler);
        using var api = new OsuApiClient(http);
        var tasks = Enumerable.Range(0, 7).Select(i => api.GetProfileAsync($"player{i}")).ToArray();
        var exhausted = Json(Profile);
        exhausted.Headers.Add("X-RateLimit-Remaining", "0");
        exhausted.Headers.Add("X-RateLimit-Reset", "60");
        handler.Requests[0].Respond(exhausted);
        await Assert.ThrowsAsync<ApiException>(() => tasks[6]);
        Assert.Equal(6, handler.Requests.Count);
        foreach (var request in handler.Requests.Skip(1))
            request.Respond(Json(Profile));
        await Task.WhenAll(tasks.Take(6));
    }

    [Theory]
    [InlineData("seconds")]
    [InlineData("unix")]
    [InlineData("date")]
    public async Task AcceptsEveryResetFormat(string format)
    {
        var clock = new TestClock();
        var reset = clock.GetUtcNow().AddSeconds(3173);
        var header = format switch
        {
            "seconds" => "3173",
            "unix" => reset.ToUnixTimeSeconds().ToString(),
            _ => reset.ToString("R")
        };
        using var http = new HttpClient(new StubHandler(_ =>
        {
            var response = Json(Profile);
            response.Headers.Add("X-RateLimit-Remaining", "0");
            response.Headers.Add("X-RateLimit-Reset", header);
            return response;
        }));
        using var api = new OsuApiClient(http, timeProvider: clock);
        await api.GetProfileAsync("test");
        Assert.Equal(reset, api.RateLimitReset);
        var error = await Assert.ThrowsAsync<ApiException>(() => api.GetSkillsAsync("test"));
        Assert.Equal(TimeSpan.FromSeconds(3173), error.RetryAfter);
    }

    [Theory]
    [InlineData("/overview")]
    [InlineData("/recent-plays")]
    [InlineData("/skills")]
    public async Task SkillCardDataOnlyRequiresSkills(string failing)
    {
        using var http = new HttpClient(new StubHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith(failing))
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            if (path.EndsWith("/skills"))
                return Json("""{"overall":50}""");
            if (path.EndsWith("/overview"))
                return Json("""{"username":"Canonical"}""");
            return Json("""{"user_id":42,"items":[]}""");
        }));
        using var api = new OsuApiClient(http);
        var load = Rhythmia.Commands.OsuCommands.LoadSkillCardDataAsync(api, "test");
        if (failing == "/skills")
        {
            await Assert.ThrowsAsync<ApiException>(() => load);
            return;
        }
        var (skills, overview, recentPlays) = await load;
        Assert.Equal(50, skills.Overall);
        Assert.Equal(failing == "/overview" ? "test" : "Canonical", overview.Username);
        Assert.Equal(failing == "/recent-plays", recentPlays is null);
    }

    internal static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Uri? LastUri { get; private set; }
        public string? LastKey { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastUri = request.RequestUri;
            LastKey = request.Headers.TryGetValues("X-API-Key", out var values) ? values.Single() : null;
            return Task.FromResult(response(request));
        }
    }

    private sealed class GatedHandler : HttpMessageHandler
    {
        private readonly SemaphoreSlim arrivals = new(0);
        private int awaited;

        public List<Pending> Requests { get; } = [];

        public async Task WaitForRequestsAsync(int count)
        {
            for (; awaited < count; awaited++)
                Assert.True(await arrivals.WaitAsync(TimeSpan.FromSeconds(10)), "Request never reached the handler.");
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var source = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            cancellationToken.Register(() => source.TrySetCanceled(cancellationToken));
            lock (Requests)
                Requests.Add(new Pending(source, cancellationToken));
            arrivals.Release();
            return source.Task;
        }

        public sealed record Pending(TaskCompletionSource<HttpResponseMessage> Source, CancellationToken Token)
        {
            public void Respond(HttpResponseMessage response) => Source.TrySetResult(response);
        }
    }

    internal sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now += duration;
    }
}
