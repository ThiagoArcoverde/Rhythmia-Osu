using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Rhythmia.Api;

public sealed class OsuApiClient : IOsuApi, IDisposable
{
    public static readonly Uri BaseUri = new("https://osu-api.animefootballtcg.store/");
    private readonly HttpClient http;
    private readonly string? apiKey;
    private readonly TimeSpan cacheTtl;
    private readonly TimeProvider clock;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, CacheEntry> cache = new();
    private DateTimeOffset? blockedUntil;
    private const int MaxResponseBytes = 2 * 1024 * 1024;

    public long? RateLimit { get; private set; }
    public long? RateLimitRemaining { get; private set; }
    public DateTimeOffset? RateLimitReset { get; private set; }

    public OsuApiClient(HttpClient http, string? apiKey = null, TimeSpan? cacheTtl = null, TimeProvider? timeProvider = null)
    {
        this.http = http;
        this.apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey;
        this.cacheTtl = cacheTtl ?? TimeSpan.FromMinutes(5);
        if (this.cacheTtl <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(cacheTtl));
        clock = timeProvider ?? TimeProvider.System;
    }

    public Task<ProfileResponse> GetProfileAsync(string username, CancellationToken cancellationToken = default) =>
        GetAsync<ProfileResponse>(PlayerPath(username), cancellationToken);

    public Task<SkillSummary> GetSkillsAsync(string username, CancellationToken cancellationToken = default) =>
        GetAsync<SkillSummary>(PlayerPath(username) + "/skills", cancellationToken);

    public Task<PlayerOverview> GetOverviewAsync(string username, CancellationToken cancellationToken = default) =>
        GetAsync<PlayerOverview>(PlayerPath(username) + "/overview", cancellationToken);

    public Task<RecentPlayList> GetRecentPlaysAsync(string username, CancellationToken cancellationToken = default) =>
        GetAsync<RecentPlayList>(PlayerPath(username) + "/recent-plays", cancellationToken);

    public Task<RecommendationList> GetRecommendationsAsync(string username, string preset = "improve",
        double? maxStars = null, string? mods = null, string? targetAxis = null,
        CancellationToken cancellationToken = default)
    {
        if (preset is not ("improve" or "farm" or "comfort"))
            throw new ApiException("Informe um foco de recomendação válido.");
        if (maxStars is { } stars && stars is not (>= 0 and <= 15))
            throw new ApiException("Informe um limite de estrelas entre 0 e 15.");
        if (mods is not (null or "NM" or "HR" or "DT" or "EZ"))
            throw new ApiException("Informe um mod válido.");
        if (targetAxis is not null && !RecommendationAxes.Contains(targetAxis))
            throw new ApiException("Informe uma habilidade válida para treinar.");
        var path = PlayerPath(username) + "/recommendations?preset=" + preset;
        if (maxStars is not null)
            path += "&sr_max=" + maxStars.Value.ToString(CultureInfo.InvariantCulture);
        if (mods is not null)
            path += "&mods=" + mods;
        if (targetAxis is not null)
            path += "&target_axes=" + targetAxis;
        // The API answers 404 both for an unknown player and for filters that match no map.
        var filtered = maxStars is not null || mods is not null || targetAxis is not null;
        return GetAsync<RecommendationList>(path, cancellationToken, filtered
            ? "Nenhum mapa encontrado com esses filtros, ou a análise do jogador ainda não está disponível. Tente afrouxar os filtros."
            : null);
    }

    public Task<SkillHistory> GetSkillHistoryAsync(string username, CancellationToken cancellationToken = default) =>
        GetAsync<SkillHistory>(PlayerPath(username) + "/skill-history", cancellationToken);

    public Task<JsonElement> GetLimitsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<JsonElement>("api/v1/limits", cancellationToken);

    private static string PlayerPath(string username)
    {
        if (!ValidUsername(username))
            throw new ApiException("Informe um nome de usuário do osu! válido.");
        return "api/v1/players/" + Uri.EscapeDataString(username);
    }

    private static readonly HashSet<string> RecommendationAxes = new(StringComparer.Ordinal)
    {
        "snap_aim", "flow_aim", "wide_angle_aim", "precision", "aim_stamina", "speed", "speed_stamina",
        "finger_control", "density_reading", "slider_control", "accuracy"
    };

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken, string? notFoundMessage = null)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var now = clock.GetUtcNow();
            if (cache.TryGetValue(path, out var cached) && cached.Expires > now)
                return Deserialize<T>(cached.Json);
            if (blockedUntil > now)
                throw RateLimited(blockedUntil.Value - now);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(BaseUri, path));
            if (apiKey is not null)
                request.Headers.Add("X-API-Key", apiKey);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            now = clock.GetUtcNow();
            UpdateRateLimits(response, now);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var delay = response.Headers.RetryAfter?.Delta
                    ?? (response.Headers.RetryAfter?.Date - now)
                    ?? (RateLimitReset - now)
                    ?? TimeSpan.FromMinutes(1);
                if (delay < TimeSpan.Zero)
                    delay = TimeSpan.Zero;
                var retryAt = now + delay;
                blockedUntil = blockedUntil > retryAt ? blockedUntil : retryAt;
                throw RateLimited(blockedUntil!.Value - now);
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new ApiException(notFoundMessage ?? "Usuário não encontrado ou análise ainda não disponível na API.");
            if (response.StatusCode is HttpStatusCode.Accepted or HttpStatusCode.NoContent)
                throw new ApiException("A análise deste perfil ainda não está disponível. Tente novamente mais tarde.");
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ApiException("A API recusou o acesso. Peça ao administrador para verificar a chave e as permissões.");
            if (!response.IsSuccessStatusCode)
                throw new ApiException("Não foi possível consultar a API do osu! agora. Tente novamente mais tarde.");

            if (response.Content.Headers.ContentLength > MaxResponseBytes)
                throw InvalidResponse();
            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int read;
            while ((read = await body.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > MaxResponseBytes)
                    throw InvalidResponse();
                buffer.Write(chunk, 0, read);
            }
            using var document = JsonDocument.Parse(buffer.ToArray());
            var json = document.RootElement.Clone();
            var result = Deserialize<T>(json);
            foreach (var key in cache.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray())
                cache.Remove(key);
            if (cache.Count >= 256)
                cache.Remove(cache.MinBy(x => x.Value.Expires).Key);
            cache[path] = new CacheEntry(json, clock.GetUtcNow() + cacheTtl);
            return result;
        }
        catch (JsonException)
        {
            throw InvalidResponse();
        }
        catch (HttpRequestException)
        {
            throw new ApiException("Não foi possível conectar à API do osu!. Tente novamente mais tarde.");
        }
        catch (IOException)
        {
            throw new ApiException("A conexão com a API foi interrompida. Tente novamente mais tarde.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ApiException("A consulta à API demorou demais. Tente novamente mais tarde.");
        }
        finally
        {
            gate.Release();
        }
    }

    private static T Deserialize<T>(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object || !json.EnumerateObject().Any())
            throw InvalidResponse();
        var result = json.Deserialize<T>(ApiJson.Options) ?? throw InvalidResponse();
        switch (result)
        {
            case ProfileResponse profile when !ValidUsername(profile.Username) || profile.UserId is null or <= 0:
            case PlayerOverview overview when !ValidUsername(overview.Username):
            case RecentPlayList plays when plays.UserId is null or <= 0 || plays.Items is null ||
                plays.Items.Any(play => play is null || play.BeatmapId is null or <= 0 || play.EndedAt is null):
            case RecommendationList list when list.UserId is null or <= 0 || list.Items is null ||
                list.Items.Any(item => item is null || item.BeatmapId is null or <= 0):
            case SkillHistory history when history.UserId is null or <= 0 || history.Baseline is null ||
                history.Steps is null || history.Steps.Any(step => step is null || step.At is null ||
                    step.Gains is null || step.Gains.Any(gain => gain is null)):
                throw InvalidResponse();
            case SkillSummary:
                if (!new[] { "overall", "overall_top_percent", "population", "strongest", "ratings", "preferences", "computed_at" }
                    .Any(name => json.TryGetProperty(name, out _)))
                    throw InvalidResponse();
                break;
        }
        return result;
    }

    private void UpdateRateLimits(HttpResponseMessage response, DateTimeOffset now)
    {
        RateLimit = ReadInteger(response, "X-RateLimit-Limit");
        RateLimitRemaining = ReadInteger(response, "X-RateLimit-Remaining");
        RateLimitReset = null;
        if (response.Headers.TryGetValues("X-RateLimit-Reset", out var values))
        {
            var value = values.FirstOrDefault();
            if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
                && seconds is >= 0 and <= 253402300799)
                RateLimitReset = DateTimeOffset.FromUnixTimeSeconds(seconds);
            else if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
                RateLimitReset = date;
        }
        if (RateLimitRemaining is <= 0)
            blockedUntil = RateLimitReset > now ? RateLimitReset : now.AddMinutes(1);
    }

    private static long? ReadInteger(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values)
        && long.TryParse(values.FirstOrDefault(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
        && value >= 0 ? value : null;

    private static ApiException InvalidResponse() =>
        new("A API retornou uma resposta inválida. Tente novamente mais tarde; nenhum dado foi inventado.");

    private static bool ValidUsername(string? username) =>
        !string.IsNullOrWhiteSpace(username) && username.Length <= 100 && !username.Any(char.IsControl);

    private static ApiException RateLimited(TimeSpan delay) =>
        new($"Limite de consultas da API atingido. Tente novamente em {Math.Ceiling(delay.TotalSeconds):0} segundos.", delay);

    public void Dispose() => gate.Dispose();

    private sealed record CacheEntry(JsonElement Json, DateTimeOffset Expires);
}
