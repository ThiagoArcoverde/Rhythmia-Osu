using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

public sealed record ChartRating(string Axis, string Family, double Value, double? TopPercent, string Color);

/// <summary>Validated chart inputs. Radar values always use the API's fixed 0–100 scale.</summary>
public sealed class SkillChartData
{
    private static readonly string[] Palette = ["#ff68a5", "#8fafff", "#ffd078", "#71ddc4", "#c79cff", "#ff977c"];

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
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < families.Length; i++)
        {
            var color = i < Palette.Length ? Palette[i] : GeneratedColor(i);
            var candidate = i + families.Length;
            while (!used.Add(color))
                color = GeneratedColor(candidate++);
            colors.Add(families[i], color);
        }
        FamilyColors = colors;
        Axes = valid.Select(r =>
            {
                var family = Family(r.Family);
                return new ChartRating(r.Axis!.Trim(), family, r.Value!.Value,
                    IsScore(r.TopPercent) ? r.TopPercent : null, colors[family]);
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

    private static string GeneratedColor(int index)
    {
        var color = SKColor.FromHsl((float)(index * 137.508 % 360), 65, 68);
        return $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}";
    }
}
