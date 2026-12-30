using Rhythmia.Api;
using SkiaSharp;
using static Rhythmia.Cards.CardTheme;

namespace Rhythmia.Cards;

/// <summary>Skill radar, strongest skills, comfort ranges and the latest plays, without network or filesystem access.</summary>
public sealed class SkillCardRenderer
{
    private const int Top = 376;
    private const int RadarBottom = 876;
    private const int MetricsBottom = 978;
    private const int PlaysTop = 1050;
    private const int PlayHeight = 200;

    public byte[] Render(SkillSummary skills, PlayerOverview overview, byte[]? avatar = null,
        IReadOnlyList<RecentPlay>? recentPlays = null, IReadOnlyDictionary<long, byte[]>? beatmapCovers = null)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(overview);
        var chart = new SkillChartData(skills);
        var plays = (recentPlays ?? []).OrderByDescending(play => play.EndedAt).Take(3).ToArray();
        var playsHeight = plays.Length == 0 ? 76 : PlayHeight;
        using var card = new CardPainter(PlaysTop + playsHeight + CardPainter.Margin);

        card.Hero(overview.Username, "Suas habilidades em foco", avatar,
            ("OVERALL", SkillChartData.IsScore(skills.Overall) ? Number(skills.Overall) : "—", CardPainter.Pink),
            ("TOP", Percent(skills.OverallTopPercent), CardPainter.Pink),
            ("RANK GLOBAL", Rank(overview.GlobalRank), CardPainter.Ink),
            ("PP", Whole(overview.Pp), CardPainter.Ink));

        card.SectionTitle("SUAS HABILIDADES", 40, Top - 22);
        card.Text("escala fixa · 0 a 100", CardPainter.Width - 40, Top - 23, 19, CardPainter.Muted, 400, SKTextAlign.Right);
        Radar(card, chart);
        Strengths(card, chart);
        Metrics(card, skills.Preferences);

        card.SectionTitle("ÚLTIMAS JOGADAS · 24H", 40, PlaysTop - 22);
        if (plays.Length == 0)
        {
            card.Box(new SKRect(24, PlaysTop, CardPainter.Width - 24, PlaysTop + playsHeight));
            card.Text(recentPlays is null ? "Partidas recentes indisponíveis" : "Nenhuma partida nas últimas 24 horas",
                CardPainter.Width / 2f, PlaysTop + 46, 22, CardPainter.Muted, 900, SKTextAlign.Center);
        }
        for (var i = 0; i < plays.Length; i++)
        {
            var cover = plays[i].SetId is { } set ? beatmapCovers?.GetValueOrDefault(set) : null;
            Play(card, plays[i], cover, 24 + i * 355);
        }
        return card.ToPng();
    }

    private static void Radar(CardPainter card, SkillChartData chart)
    {
        var bounds = new SKRect(24, Top, 684, RadarBottom);
        card.Box(bounds);
        if (!chart.HasRadar)
        {
            card.Text("Radar indisponível · exige 3 habilidades", bounds.MidX, bounds.MidY, 22, CardPainter.Muted, 600,
                SKTextAlign.Center);
        }
        else
        {
            var axes = chart.Axes.OrderBy(axis => RadarAxisOrder(axis.Axis)).ToArray();
            var labelled = card.Radar(new SKPoint(bounds.MidX, 608), 170, 18, bounds,
                axes.Select(axis => (CardPainter.Label(axis.Axis), SKColor.Parse(chart.FamilyColors[axis.Family]))).ToArray(),
                (axes.Select(axis => axis.Value).ToArray(), CardPainter.Pink));
            if (!labelled)
                card.Text($"{axes.Length} habilidades · nomes ocultos por falta de espaço", bounds.MidX, Top + 32, 17,
                    CardPainter.Muted, 600, SKTextAlign.Center);
        }

        var families = chart.Axes.Select(axis => axis.Family).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        if (families.Length == 0) return;
        // One cell per family: with too many of them only the coloured markers fit.
        var cell = (bounds.Width - 48) / families.Length;
        var marker = Math.Min(12, cell / 2);
        for (var i = 0; i < families.Length; i++)
        {
            var x = bounds.Left + 24 + i * cell;
            card.Rect(new SKRect(x, 846, x + marker, 846 + marker), SKColor.Parse(chart.FamilyColors[families[i]]), 3);
            if (cell >= 60)
                card.Text(CardPainter.Label(families[i]), x + marker + 8, 858, 18, CardPainter.Light, cell - marker - 16);
        }
    }

    private static void Strengths(CardPainter card, SkillChartData chart)
    {
        card.Box(new SKRect(698, Top, 1076, RadarBottom));
        card.Star(new SKPoint(732, Top + 32), 11, CardPainter.Gold);
        card.Text("PONTOS FORTES", 752, Top + 38, 18, CardPainter.Muted, 300, bold: true);
        if (chart.TopRatings.Count == 0)
            card.Text("Avaliações indisponíveis", 887, 630, 22, CardPainter.Muted, 330, SKTextAlign.Center);
        for (var i = 0; i < chart.TopRatings.Count; i++)
        {
            var rating = chart.TopRatings[i];
            var y = Top + 82 + i * 86;
            var color = SKColor.Parse(chart.FamilyColors[rating.Family]);
            card.Text(CardPainter.Label(rating.Axis), 722, y, 23, CardPainter.Ink, 220);
            card.Text(Number(rating.Value), 1052, y + 2, 30, color, 100, SKTextAlign.Right, bold: true);
            card.Bar(new SKRect(722, y + 13, 1052, y + 25), rating.Value, color);
            card.Text($"topo {Percent(rating.TopPercent)}", 722, y + 48, 17, CardPainter.Muted, 330);
        }
    }

    private static void Metrics(CardPainter card, SkillPreferences? preferences)
    {
        var range = preferences?.ArLow is >= 0 and <= 11 && preferences.ArHigh is >= 0 and <= 11 &&
            preferences.ArLow <= preferences.ArHigh ? $"{Number(preferences.ArLow)}–{Number(preferences.ArHigh)}" : "—";
        (string Label, string Value, bool Star)[] metrics =
        [
            ("SR CONFORTO", Number(preferences?.SrComfort), true),
            ("SR DE PICO", Number(preferences?.SrPeak), true),
            ("FAIXA DE AR", range, false)
        ];
        for (var i = 0; i < metrics.Length; i++)
        {
            var x = 24 + i * 355f;
            card.Box(new SKRect(x, RadarBottom + 14, x + 342, MetricsBottom));
            if (metrics[i].Star) card.Star(new SKPoint(x + 38, 934), 15, CardPainter.Gold);
            card.Text(metrics[i].Label, x + (metrics[i].Star ? 64 : 24), 941, 19, CardPainter.Muted, 150);
            card.Text(metrics[i].Value, x + 320, 946, 34, CardPainter.Ink, 170, SKTextAlign.Right, bold: true);
        }
    }

    private static void Play(CardPainter card, RecentPlay play, byte[]? cover, float x)
    {
        const float y = PlaysTop;
        card.Banner(cover, new SKRect(x, y, x + 342, y + PlayHeight), 18);
        var result = play.Passed == false ? "FAIL" : string.IsNullOrWhiteSpace(play.Grade)
            ? play.Passed == true ? "PASS" : "—" : play.Grade;
        var accuracy = play.Accuracy is >= 0 and <= 1 ? $"{Number(play.Accuracy * 100)}%" : "—";
        card.Text(Or(play.Title, "Mapa não informado"), x + 20, y + 40, 23, CardPainter.Ink, 226, bold: true);
        card.Text(result, x + 322, y + 50, result.Length > 2 ? 26 : 44, GradeColor(result), 80, SKTextAlign.Right, bold: true);
        card.Text(Or(play.Artist, "Artista não informado"), x + 20, y + 66, 17, CardPainter.Light, 226);
        card.Text(Or(play.Version, "Dificuldade não informada"), x + 20, y + 90, 17, CardPainter.Light, 300);

        card.Star(new SKPoint(x + 29, y + 119), 10, CardPainter.Gold);
        card.Text(Number(play.Sr), x + 46, y + 126, 20, CardPainter.Ink, 66, bold: true);
        card.Text(accuracy, x + 122, y + 126, 20, CardPainter.Ink, 92, bold: true);
        card.Text($"{Whole(play.Pp)} PP", x + 322, y + 126, 20, CardPainter.Ink, 100, SKTextAlign.Right, bold: true);
        card.Text($"{Whole(play.MaxCombo)}x", x + 20, y + 154, 18, CardPainter.Light, 100);
        card.Text($"{Whole(play.Misses)} {(play.Misses == 1 ? "miss" : "misses")}", x + 122, y + 154, 18, CardPainter.Light, 190);
        card.Text(Mods(play.Mods), x + 20, y + 182, 18, CardPainter.Pink, 300, bold: true);
    }

    private static string Or(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
}
