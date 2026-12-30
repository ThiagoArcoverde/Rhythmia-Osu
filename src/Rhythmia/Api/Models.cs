using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rhythmia.Api;

public sealed record ProfileResponse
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

public sealed record SkillSummary
{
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

public sealed record PlayerOverview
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

public sealed record RecentPlayList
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

public static class ApiJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict
    };
}
