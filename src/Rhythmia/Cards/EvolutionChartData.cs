using Rhythmia.Api;

namespace Rhythmia.Cards;

public sealed record EvolutionPoint(DateTimeOffset At, double Value);

public sealed record EvolutionSeries(string Axis, string Color, IReadOnlyList<EvolutionPoint> Points)
{
    public double First => Points[0].Value;
    public double Last => Points[^1].Value;
}

/// <summary>Replays the API history: each skill starts at its baseline and follows the gains in time order.</summary>
public sealed class EvolutionChartData
{
    public const int MaximumAxes = 24;
    public IReadOnlyList<EvolutionPoint> Overall { get; }
    public IReadOnlyList<EvolutionSeries> Skills { get; }
    public DateTimeOffset? Start { get; }
    public DateTimeOffset? End { get; }
    public int PlayCount { get; }
    public bool HasEnoughHistory => PlayCount >= 2 && End > Start;

    public EvolutionChartData(SkillHistory history)
    {
        ArgumentNullException.ThrowIfNull(history);
        var steps = (history.Steps ?? []).Where(step => step.At is not null).OrderBy(step => step.At).ToArray();
        PlayCount = steps.Select(step => step.At).Distinct().Count();
        if (steps.Length == 0)
        {
            Overall = [];
            Skills = [];
            return;
        }
        Start = history.RatedFrom is { } rated && rated < steps[0].At ? rated : steps[0].At!.Value;
        End = steps[^1].At;

        var overall = new List<EvolutionPoint>();
        Add(overall, Start.Value, history.BaselineOverall);
        var series = new Dictionary<string, List<EvolutionPoint>>(StringComparer.Ordinal);
        List<EvolutionPoint> Series(string axis)
        {
            if (series.TryGetValue(axis, out var points)) return points;
            if (series.Count >= MaximumAxes)
                throw new ArgumentException($"Há habilidades demais para um cartão legível (limite: {MaximumAxes}).");
            return series[axis] = [];
        }
        foreach (var (axis, value) in history.Baseline ?? [])
        {
            if (!string.IsNullOrWhiteSpace(axis))
                Add(Series(axis), Start.Value, value);
        }
        foreach (var step in steps)
        {
            Add(overall, step.At!.Value, step.Overall);
            foreach (var gain in step.Gains ?? [])
            {
                if (!string.IsNullOrWhiteSpace(gain.Axis))
                    Add(Series(gain.Axis), step.At.Value, gain.After);
            }
        }
        Overall = overall;

        // Reuse the skills card color assignment so a skill keeps its color across cards.
        var current = series.Where(pair => pair.Value.Count > 0).Select(pair => new SkillRating
        {
            Axis = pair.Key,
            Family = history.Families?.GetValueOrDefault(pair.Key),
            Value = pair.Value[^1].Value
        }).ToList();
        Skills = new SkillChartData(new SkillSummary { Ratings = current }).Axes
            .OrderBy(rating => rating.Family, StringComparer.Ordinal).ThenByDescending(rating => rating.Value)
            .Select(rating => new EvolutionSeries(rating.Axis, rating.Color,
                series.First(pair => pair.Key.Trim() == rating.Axis).Value))
            .ToArray();
    }

    private static void Add(List<EvolutionPoint> points, DateTimeOffset at, double? value)
    {
        if (SkillChartData.IsScore(value))
            points.Add(new EvolutionPoint(at, value!.Value));
    }
}
