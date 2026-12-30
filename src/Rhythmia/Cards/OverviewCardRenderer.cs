using System.Globalization;
using System.Text.Json;
using Rhythmia.Api;
using SkiaSharp;
using static Rhythmia.Cards.CardJson;
using static Rhythmia.Cards.CardTheme;

namespace Rhythmia.Cards;

/// <summary>Account numbers, playing style and the newest and oldest top plays of one player.</summary>
public static class OverviewCardRenderer
{
    private const int Width = CardPainter.Width;
    private const int PlaysTop = 740;
    private const int PlayHeight = 184;
    private const int PlayGap = 14;
    private const string Missing = "—";

    public static byte[] Render(PlayerOverview overview, byte[]? avatar = null, byte[]? newestCover = null,
        byte[]? oldestCover = null)
    {
        ArgumentNullException.ThrowIfNull(overview);
        var summary = overview.Summary;
        var newest = Property(summary, "newest");
        var oldest = Property(summary, "oldest");
        var plays = new List<(string Label, JsonElement Play, byte[]? Cover)>();
        if (newest.ValueKind == JsonValueKind.Object) plays.Add(("MAIS RECENTE", newest, newestCover));
        if (oldest.ValueKind == JsonValueKind.Object && !SamePlay(newest, oldest)) plays.Add(("MAIS ANTIGA", oldest, oldestCover));

        using var card = new CardPainter(PlaysTop + Math.Max(plays.Count, 1) * (PlayHeight + PlayGap) + 10);
        card.Hero(overview.Username, "Resumo do jogador · " +
            (string.IsNullOrWhiteSpace(overview.CountryCode) ? "país indisponível" : overview.CountryCode), avatar,
            ("RANK GLOBAL", Rank(overview.GlobalRank), CardPainter.Pink),
            ("RANK NO PAÍS", Rank(overview.CountryRank), CardPainter.Pink),
            ("PP", Whole(overview.Pp), CardPainter.Ink),
            ("PRECISÃO", IsNonNegative(overview.Accuracy) ? $"{CardPainter.Number(overview.Accuracy)}%" : Missing, CardPainter.Ink),
            ("JOGADAS", Whole(overview.PlayCount), CardPainter.Ink));
        Style(card, summary);

        card.SectionTitle("MARCOS DO SEU TOP", 40, PlaysTop - 22);
        if (plays.Count == 0)
        {
            card.Box(new SKRect(24, PlaysTop, Width - 24, PlaysTop + PlayHeight));
            card.Text("Top plays indisponíveis", Width / 2f, PlaysTop + 100, 24, CardPainter.Muted, 800, SKTextAlign.Center);
        }
        for (var i = 0; i < plays.Count; i++)
            Play(card, plays[i].Label, plays[i].Play, plays[i].Cover, PlaysTop + i * (PlayHeight + PlayGap));
        return card.ToPng();
    }

    private static void Style(CardPainter card, JsonElement summary)
    {
        card.SectionTitle("SEU ESTILO", 40, 354);
        var analysed = Count(Property(summary, "count"));
        card.Text(analysed is null ? "Top plays analisadas: —" : $"nas suas {Whole(analysed)} melhores jogadas", Width - 40, 353, 19,
            CardPainter.Muted, 600, SKTextAlign.Right);

        // Favourite mod, as a share of the analysed plays.
        card.Box(new SKRect(24, 376, 366, 566));
        var share = Fraction(Property(summary, "most_used_mod_share"));
        card.Gauge(new SKPoint(114, 471), 62, share, CardPainter.Pink);
        card.Text(JsonText(Property(summary, "most_used_mod")) ?? Missing, 114, 483, 32, CardPainter.Ink, 96, SKTextAlign.Center,
            bold: true);
        card.Text("MOD FAVORITO", 200, 440, 17, CardPainter.Muted, 154);
        card.Text(Share(share), 200, 486, 40, CardPainter.Ink, 154,
            bold: true);
        card.Text("das jogadas", 200, 516, 18, CardPainter.Muted, 154);

        Spread(card, 379, "BPM", Value(summary, "bpm_median"), Value(summary, "bpm_min"), Value(summary, "bpm_max"),
            Value(summary, "bpm_median"), "mediana", CardPainter.Blue);
        Spread(card, 734, "MAIOR PP", Value(summary, "pp_max"), Value(summary, "pp_min"), Value(summary, "pp_max"),
            Value(summary, "pp_max"), null, CardPainter.Gold);

        card.Box(new SKRect(24, 580, 543, 668));
        card.Star(new SKPoint(66, 625), 19, CardPainter.Gold);
        card.Text("ESTRELAS (MEDIANA)", 104, 632, 19, CardPainter.Muted, 260);
        var stars = Value(summary, "sr_median");
        card.Text(stars is null ? Missing : CardPainter.Number(stars), 517, 639, 40, CardPainter.Ink, 140, SKTextAlign.Right, bold: true);

        card.Box(new SKRect(557, 580, Width - 24, 668));
        card.Clock(new SKPoint(599, 624), 17, CardPainter.Gold);
        card.Text("DURAÇÃO (MEDIANA)", 637, 632, 19, CardPainter.Muted, 260);
        card.Text(RecommendationCardRenderer.Length(Value(summary, "length_median_s")) ?? Missing, 1050, 639, 40, CardPainter.Ink, 140,
            SKTextAlign.Right, bold: true);
    }

    /// <summary>A headline number over its range, with a marker where the number falls.</summary>
    private static void Spread(CardPainter card, float x, string label, double? headline, double? low, double? high,
        double? marker, string? note, SKColor color)
    {
        card.Box(new SKRect(x, 376, x + 342, 566));
        card.Text(label, x + 24, 412, 17, CardPainter.Muted, 200);
        card.Text(Whole(headline), x + 24, 468, 50, CardPainter.Ink, 200, bold: true);
        if (note is not null) card.Text(note, x + 318, 412, 17, CardPainter.Muted, 120, SKTextAlign.Right);
        var track = new SKRect(x + 24, 500, x + 318, 512);
        card.Bar(track, low <= high ? 100 : 0, color);
        if (low < high && marker >= low && marker <= high)
        {
            var at = new SKPoint(track.Left + (float)(track.Width * (marker!.Value - low!.Value) / (high!.Value - low.Value)), 506);
            card.Dot(at, 13, CardPainter.Panel);
            card.Dot(at, 9, CardPainter.Ink);
        }
        card.Text(Whole(low), track.Left, 544, 20, CardPainter.Muted, 120);
        card.Text(Whole(high), track.Right, 544, 20, CardPainter.Muted, 120, SKTextAlign.Right);
    }

    private static void Play(CardPainter card, string label, JsonElement play, byte[]? cover, float y)
    {
        var bounds = new SKRect(24, y, Width - 24, y + PlayHeight);
        card.Banner(cover, bounds, 18);
        var date = JsonText(Property(play, "ended_at")) is { } raw && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var ended) ? $" · {ended.UtcDateTime.ToString("dd/MM/yyyy", CardPainter.Culture)}" : "";
        card.Tag(label + date, 48, y + 18, 30, CardPainter.Pink);
        card.Text(JsonText(Property(play, "title")) ?? "Mapa não informado", 48, y + 86, 32, CardPainter.Ink, 800, bold: true);
        card.Text($"{JsonText(Property(play, "artist")) ?? "Artista não informado"} · " +
            $"{JsonText(Property(play, "version")) ?? "Dificuldade não informada"}", 48, y + 114, 20, CardPainter.Light, 800);

        var accuracy = Fraction(Property(play, "accuracy"));
        var combo = Count(Property(play, "max_combo"));
        var misses = Count(Property(play, "misses"));
        var stars = Value(play, "sr");
        card.Star(new SKPoint(60, y + 151), 13, CardPainter.Gold);
        (string Value, SKColor Color, float Width)[] facts =
        [
            (stars is null ? Missing : CardPainter.Number(stars), CardPainter.Ink, 90),
            (Mods(Strings(Property(play, "mods"))), CardPainter.Pink, 116),
            (accuracy is null ? Missing : $"{CardPainter.Number(accuracy * 100)}%", CardPainter.Ink, 120),
            ($"{Whole(Value(play, "pp"))} PP", CardPainter.Ink, 116),
            ($"{Whole(combo)}x", CardPainter.Ink, 116),
            (misses is null ? "misses: —" : misses == 0 ? "sem miss" : misses == 1 ? "1 miss" : $"{Whole(misses)} misses",
                CardPainter.Light, 160)
        ];
        var x = 82f;
        foreach (var fact in facts)
        {
            card.Text(fact.Value, x, y + 160, 23, fact.Color, fact.Width, bold: true);
            x += fact.Width + 14;
        }
        if (JsonText(Property(play, "grade")) is { } grade)
            card.Text(grade, Width - 60, y + 118, 92, GradeColor(grade), 180, SKTextAlign.Right, bold: true);
    }

    private static bool SamePlay(JsonElement first, JsonElement second) =>
        Count(Property(first, "score_id")) is { } id && id == Count(Property(second, "score_id"));

    private static double? Value(JsonElement parent, string name) => NonNegative(Property(parent, name));
}
