using System.Globalization;
using Discord;
using Rhythmia.Api;

namespace Rhythmia.Commands;

public static class RecommendationText
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    private const int MaximumLabel = 24;

    /// <summary>The card is an image, so each row gets a link button with the same number.</summary>
    public static MessageComponent Buttons(IEnumerable<Recommendation> items)
    {
        var builder = new ComponentBuilder();
        foreach (var (item, index) in items.Select((item, index) => (item, index)))
        {
            var url = "https://osu.ppy.sh/beatmaps/" + item.BeatmapId!.Value.ToString(CultureInfo.InvariantCulture);
            builder.WithButton($"{index + 1}. {Label(item)}", style: ButtonStyle.Link, url: url);
        }
        return builder.Build();
    }

    // Buttons do not interpret markdown, so the name only needs to be short and printable.
    private static string Label(Recommendation item)
    {
        var name = string.IsNullOrWhiteSpace(item.Song) ? item.Title : item.Song;
        var elements = new StringInfo(string.Concat((name ?? "").Where(ch => !char.IsControl(ch))).Trim());
        if (elements.LengthInTextElements == 0) return "Abrir mapa";
        return elements.LengthInTextElements <= MaximumLabel ? elements.String
            : elements.SubstringByTextElements(0, MaximumLabel - 1).TrimEnd() + "…";
    }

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
