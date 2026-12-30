using System.Text.Json;

namespace Rhythmia.Api;

public interface IOsuApi
{
    Task<ProfileResponse> GetProfileAsync(string username, CancellationToken cancellationToken = default);
    Task<SkillSummary> GetSkillsAsync(string username, CancellationToken cancellationToken = default);
    Task<PlayerOverview> GetOverviewAsync(string username, CancellationToken cancellationToken = default);
    Task<RecentPlayList> GetRecentPlaysAsync(string username, CancellationToken cancellationToken = default);
    Task<JsonElement> GetLimitsAsync(CancellationToken cancellationToken = default);
}

public sealed class ApiException(string message, TimeSpan? retryAfter = null) : Exception(message)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
