using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rhythmia.Api;

public abstract record ApiResult
{
    /// <summary>Age of the data when the quota ran out and an expired answer was used; null when it is current.</summary>
    [JsonIgnore]
    public TimeSpan? StaleFor { get; init; }
}

public sealed record ProfileResponse : ApiResult
{
    public long? UserId { get; init; }
    public string? Username { get; init; }
    public long? GlobalRank { get; init; }
    public double? Pp { get; init; }
    public JsonElement Ability { get; init; }
    public JsonElement Demonstrated { get; init; }
    public JsonElement Confidence { get; init; }
    public JsonElement Traits { get; init; }
    public DateTimeOffset? ComputedAt { get; init; }
}

public sealed record SkillSummary : ApiResult
{
    public long? UserId { get; init; }
    public double? Overall { get; init; }
    public double? OverallTopPercent { get; init; }
    public long? Population { get; init; }
    public JsonElement Strongest { get; init; }
    public List<SkillRating>? Ratings { get; init; }
    public SkillPreferences? Preferences { get; init; }
    public DateTimeOffset? ComputedAt { get; init; }
}

public sealed record SkillRating
{
    public string? Axis { get; init; }
    public string? Family { get; init; }
    public double? Value { get; init; }
    public double? TopPercent { get; init; }
    public JsonElement Confidence { get; init; }
}

public sealed record SkillPreferences
{
    public double? SrComfort { get; init; }
    public double? SrPeak { get; init; }
    public double? ArLow { get; init; }
    public double? ArHigh { get; init; }
    public double? LengthS { get; init; }
}

public sealed record PlayerOverview : ApiResult
{
    public string? Username { get; init; }
    public string? AvatarUrl { get; init; }
    public string? CountryCode { get; init; }
    public long? GlobalRank { get; init; }
    public long? CountryRank { get; init; }
    public double? Pp { get; init; }
    public double? Accuracy { get; init; }
    public long? PlayCount { get; init; }
    public JsonElement Summary { get; init; }
}

public sealed record RecentPlayList : ApiResult
{
    public long? UserId { get; init; }
    public List<RecentPlay>? Items { get; init; }
}

public sealed record RecentPlay
{
    public long? BeatmapId { get; init; }
    public long? SetId { get; init; }
    public string? Artist { get; init; }
    public string? Title { get; init; }
    public string? Version { get; init; }
    public double? Sr { get; init; }
    public double? Accuracy { get; init; }
    public double? Pp { get; init; }
    public long? MaxCombo { get; init; }
    public long? Misses { get; init; }
    public string? Grade { get; init; }
    public bool? Passed { get; init; }
    public List<string>? Mods { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
}

public sealed record RecommendationList : ApiResult
{
    public long? UserId { get; init; }
    public List<Recommendation>? Items { get; init; }
}

public sealed record Recommendation
{
    public long? BeatmapId { get; init; }
    public long? SetId { get; init; }
    public int? Status { get; init; }
    public string? Variant { get; init; }
    public double? Sr { get; init; }
    public string? Title { get; init; }
    public string? Artist { get; init; }
    public string? Song { get; init; }
    public string? Version { get; init; }
    public string? Creator { get; init; }
    public RecommendationPrediction? Predicted { get; init; }
    public List<RecommendationReason>? Reasons { get; init; }
}

/// <summary>Map facts as played, already adjusted to the requested mod or speed.</summary>
public sealed record MapDetail
{
    public long? BeatmapId { get; init; }
    public double? Bpm { get; init; }
    public double? LengthS { get; init; }
}

public sealed record RecommendationPrediction
{
    public double? FcProb { get; init; }
    public double? EstAcc { get; init; }
    public double? ExpectedPp { get; init; }
    public double? PpGain { get; init; }
}

public sealed record RecommendationReason
{
    public string? Type { get; init; }
    public string? Axis { get; init; }
}

public sealed record SkillHistory : ApiResult
{
    public long? UserId { get; init; }
    public DateTimeOffset? RatedFrom { get; init; }
    public Dictionary<string, double>? Baseline { get; init; }
    public double? BaselineOverall { get; init; }
    public Dictionary<string, string>? Families { get; init; }
    public List<SkillStep>? Steps { get; init; }
    public long? EvidenceCount { get; init; }
}

public sealed record SkillStep
{
    public DateTimeOffset? At { get; init; }
    public double? Overall { get; init; }
    public List<SkillGain>? Gains { get; init; }
}

public sealed record SkillGain
{
    public string? Axis { get; init; }
    public double? After { get; init; }
}

public static class ApiJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict
    };
}
