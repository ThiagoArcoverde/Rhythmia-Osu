using System.Globalization;
using Discord;
using Rhythmia.Api;

namespace Rhythmia.Commands;

public static class RecommendationFields
{
    public const int Maximum = 5;
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    public static void Add(EmbedBuilder embed, RecommendationList recommendations)
    {
        // The API already ranks the items; only the first ones fit a readable message.
        var items = (recommendations.Items ?? []).Where(item => item.BeatmapId is > 0)
            .DistinctBy(item => (item.BeatmapId, item.Variant)).Take(Maximum).ToArray();
        if (items.Length == 0)
        {
            embed.WithDescription("Nenhum beatmap recomendado com esses critérios. Tente outros filtros.");
            return;
        }
        embed.WithDescription("SR, precisão, FC e PP são estimativas da API.");
        foreach (var (item, index) in items.Select((item, index) => (item, index)))
        {
            var name = string.IsNullOrWhiteSpace(item.Song)
                ? DiscordText.Safe(item.Title, 180)
                : DiscordText.Safe($"{item.Artist} - {item.Song} [{item.Version}]", 180);
            var facts = new[]
            {
                item.Sr is >= 0 and <= 100 ? $"★ {item.Sr.Value.ToString("N2", Portuguese)}" : "★ indisponível",
                "Mods: " + DiscordText.Safe(item.Variant, 30),
                "Mapper: " + DiscordText.Safe(item.Creator, 60)
            };
            var predicted = item.Predicted;
            var estimates = new[]
            {
                "Precisão: " + Ratio(predicted?.EstAcc),
                "FC: " + Ratio(predicted?.FcProb),
                "PP: " + Points(predicted?.ExpectedPp),
                predicted?.PpGain is >= 0.5 ? $"Ganho: +{Points(predicted.PpGain)}" : null
            };
            var lines = new List<string>
            {
                string.Join(" · ", facts),
                string.Join(" · ", estimates.OfType<string>())
            };
            var training = (item.Reasons ?? []).Where(reason => reason?.Type == "stretch" && !string.IsNullOrWhiteSpace(reason.Axis))
                .Select(reason => Label(reason.Axis!)).Distinct().Take(3).ToArray();
            if (training.Length > 0)
                lines.Add("Treina: " + DiscordText.Safe(string.Join(", ", training), 150));
            lines.Add($"[Abrir no osu!](https://osu.ppy.sh/beatmaps/{item.BeatmapId!.Value.ToString(CultureInfo.InvariantCulture)})");
            embed.AddField($"{index + 1}. {name}", string.Join('\n', lines));
        }
    }

    private static string Ratio(double? value) =>
        value is >= 0 and <= 1 ? (value.Value * 100).ToString("N0", Portuguese) + "%" : "indisponível";

    private static string Points(double? value) =>
        value is >= 0 and <= 100_000 ? value.Value.ToString("N0", Portuguese) : "indisponível";

    private static string Label(string axis) => Portuguese.TextInfo.ToTitleCase(axis.Replace('_', ' '));
}
