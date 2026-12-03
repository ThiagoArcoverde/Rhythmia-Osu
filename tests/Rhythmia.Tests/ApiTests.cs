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

    internal sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now += duration;
    }
}
