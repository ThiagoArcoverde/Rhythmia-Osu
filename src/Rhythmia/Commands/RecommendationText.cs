using System.Globalization;
using Rhythmia.Api;

namespace Rhythmia.Commands;

public static class RecommendationText
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>The card is an image, so the message carries the links, numbered like the rows.</summary>
    public static string Links(IEnumerable<Recommendation> items) => string.Join('\n', items.Select((item, index) =>
    {
        var name = string.IsNullOrWhiteSpace(item.Song) ? item.Title : $"{item.Artist} - {item.Song} [{item.Version}]";
        return $"**{index + 1}.** [{DiscordText.Safe(name, 180)}](https://osu.ppy.sh/beatmaps/" +
            $"{item.BeatmapId!.Value.ToString(CultureInfo.InvariantCulture)})";
    }));

    public static string Criteria(string focus, double? maxStars, string? mods, string? training)
    {
        var parts = new[]
        {
            "Foco: " + focus switch { "farm" => "farmar PP", "comfort" => "conforto", _ => "evoluir" },
            mods is null ? null : "mod " + mods,
            maxStars is null ? null : $"até {maxStars.Value.ToString("0.##", Portuguese)} estrelas",
            training is null ? null : "treinar " + Portuguese.TextInfo.ToTitleCase(training.Replace('_', ' '))
        };
        return string.Join(" · ", parts.OfType<string>());
    }
}
