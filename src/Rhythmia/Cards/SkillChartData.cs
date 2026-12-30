using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

public sealed record ChartRating(string Axis, string Family, double Value, double? TopPercent, string Color);

/// <summary>Validated chart inputs. Radar values always use the API's fixed 0–100 scale.</summary>
public sealed class SkillChartData
{
    private static readonly IReadOnlyDictionary<string, string> KnownColors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["accuracy"] = "#ff68a5",
        ["aim"] = "#8fafff",
        ["reading"] = "#ffd078",
        ["tapping"] = "#ff6666",
        ["tech"] = "#c79cff"
    };

    public const double Minimum = 0;
    public const double Maximum = 100;
    public const int MaximumRatings = 256;
    public IReadOnlyList<ChartRating> Axes { get; }
    public IReadOnlyList<ChartRating> TopRatings { get; }
    public IReadOnlyDictionary<string, string> FamilyColors { get; }
    public bool HasRadar => Axes.Count >= 3;

    public SkillChartData(SkillSummary skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        // Bound input before color assignment and layout; excessive data is never silently truncated.
        if (skills.Ratings is { Count: > MaximumRatings })
            throw new ArgumentException($"Há avaliações demais para gerar um cartão legível (limite: {MaximumRatings}).",
                nameof(skills));
        var valid = (skills.Ratings ?? [])
            .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Axis) && IsScore(r.Value))
            .ToArray();
        var families = valid.Select(r => Family(r.Family)).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        var colors = new Dictionary<string, string>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var family in families)
        {
            var candidate = 0;
            var color = KnownColors.TryGetValue(family, out var known) ? known : GeneratedColor(candidate++);
            while (!used.Add(color))
                color = GeneratedColor(candidate++);
            colors.Add(family, color);
        }
        FamilyColors = colors;
        var axisColors = new Dictionary<(string Family, string Axis), string>();
        foreach (var group in valid.GroupBy(r => Family(r.Family), StringComparer.Ordinal))
        {
            var baseColor = SKColor.Parse(colors[group.Key]);
            baseColor.ToHsl(out var hue, out _, out _);
            var usedShades = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var axes = group.Select(r => r.Axis!.Trim()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            foreach (var axis in axes)
            {
                var shade = TappingShade(group.Key, axis);
                if (shade is not null && usedShades.Add(shade))
                    axisColors.Add((group.Key, axis), shade);
            }
            foreach (var axis in axes)
            {
                if (axisColors.ContainsKey((group.Key, axis))) continue;
                var key = axis.Replace('_', ' ').ToLowerInvariant();
                var index = group.Key.Equals("aim", StringComparison.OrdinalIgnoreCase) && key == "snap aim" ? 0
                    : group.Key.Equals("aim", StringComparison.OrdinalIgnoreCase) && key == "aim stamina" ? 30
                    : (int)(StableHash(key) % 333);
                string? shade = null;
                for (var attempt = 0; attempt < 333; attempt++)
                {
                    var lightness = 52 + index % 37;
                    var saturation = 68 + index / 37 % 9 * 3;
                    var color = SKColor.FromHsl(hue, saturation, lightness);
                    var candidate = $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}";
                    if (usedShades.Add(candidate))
                    {
                        shade = candidate;
                        break;
                    }
                    index = (index + 1) % 333;
                }
                if (shade is null)
                    throw new InvalidOperationException("Não foi possível gerar cores distintas para todas as habilidades do skillset.");
                axisColors.Add((group.Key, axis), shade);
            }
        }
        Axes = valid.Select(r =>
            {
                var family = Family(r.Family);
                var axis = r.Axis!.Trim();
                return new ChartRating(axis, family, r.Value!.Value,
                    IsScore(r.TopPercent) ? r.TopPercent : null, axisColors[(family, axis)]);
            }).ToArray();
        TopRatings = Axes.OrderByDescending(r => r.Value)
            .ThenBy(r => r.Axis, StringComparer.Ordinal)
            .ThenBy(r => r.Family, StringComparer.Ordinal)
            .Take(5).ToArray();
    }

    public static bool IsScore(double? value) =>
        value is >= Minimum and <= Maximum && double.IsFinite(value.Value);

    private static string Family(string? family) =>
        string.IsNullOrWhiteSpace(family) ? "Não informada" : family.Trim();

    /// <summary>Skillset colour of a known skill, for cards that do not carry the ratings.</summary>
    public static SKColor AxisColor(string axis) => SKColor.Parse(KnownColors[axis.Replace(' ', '_').ToLowerInvariant() switch
    {
        "speed" or "speed_stamina" or "finger_control" => "tapping",
        "density_reading" => "reading",
        "slider_control" => "tech",
        "accuracy" => "accuracy",
        _ => "aim"
    }]);

    private static string? TappingShade(string family, string axis)
    {
        if (!family.Equals("tapping", StringComparison.OrdinalIgnoreCase)) return null;
        return axis.Replace('_', ' ').ToLowerInvariant() switch
        {
            "speed" => "#DC143C",
            "speed stamina" => "#F04444",
            "finger control" => "#FF7970",
            _ => null
        };
    }

    private static uint StableHash(string value)
    {
        var hash = 2166136261u;
        foreach (var ch in value)
            hash = unchecked((hash ^ ch) * 16777619u);
        return hash;
    }

    private static string GeneratedColor(int index)
    {
        var color = SKColor.FromHsl((float)(index * 137.508 % 360), 65, 68);
        return $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}";
    }
}
