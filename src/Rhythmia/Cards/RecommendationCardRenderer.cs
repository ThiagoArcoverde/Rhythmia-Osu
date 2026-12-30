using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>One row per suggested beatmap: cover, difficulty, estimates and the skill it trains.</summary>
public static class RecommendationCardRenderer
{
    public const int Maximum = 5;
    private const int Width = 1100;
    private const int RowTop = 190;
    private const int RowHeight = 168;
    private const int RowGap = 14;

    /// <summary>
    /// Keeps the API ranking, but puts maps that train the requested skill first and never repeats a mapset,
    /// since the API lists the same map once per mod.
    /// </summary>
    public static IReadOnlyList<Recommendation> Select(RecommendationList recommendations, string? training = null) =>
        (recommendations.Items ?? []).Where(item => item.BeatmapId is > 0)
            .OrderByDescending(item => training is not null && Trains(item).Contains(training))
            .DistinctBy(item => item.SetId is > 0 ? (true, item.SetId.Value) : (false, item.BeatmapId!.Value))
            .Take(Maximum).ToArray();

    public static IReadOnlyList<string> Trains(Recommendation item) => (item.Reasons ?? [])
        .Where(reason => reason?.Type == "stretch" && !string.IsNullOrWhiteSpace(reason.Axis))
        .Select(reason => reason.Axis!).Distinct(StringComparer.Ordinal).Take(3).ToArray();

    /// <summary>Only ranked and approved maps award pp.</summary>
    public static bool AwardsPp(Recommendation item) => item.Status is 1 or 2;

    public static byte[] Render(string username, string criteria, IReadOnlyList<Recommendation> items,
        byte[]? avatar = null, IReadOnlyDictionary<long, byte[]>? covers = null,
        IReadOnlyDictionary<long, MapDetail>? details = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(items.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(items.Count, Maximum);
        using var card = new CardPainter(Width, RowTop + items.Count * (RowHeight + RowGap) + 44);
        card.Header(new SKRect(24, 24, Width - 24, 164), 780);
        card.Avatar(avatar, new SKRect(44, 42, 148, 146), CardPainter.Pink);
        card.Text(username, 176, 90, 42, CardPainter.Ink, 540, bold: true);
        card.Text(criteria, 176, 130, 21, CardPainter.Muted, 660);
        card.Text("RHYTHMIA", Width - 48, 90, 36, CardPainter.Pink, 260, SKTextAlign.Right, bold: true);

        for (var i = 0; i < items.Count; i++)
        {
            var cover = items[i].SetId is { } set ? covers?.GetValueOrDefault(set) : null;
            Row(card, i + 1, items[i], cover, details?.GetValueOrDefault(items[i].BeatmapId!.Value), RowTop + i * (RowHeight + RowGap));
        }
        card.Text("Precisão, chance de FC e PP são estimativas · estrelas, duração e BPM já com o mod", Width / 2f,
            card.Canvas.DeviceClipBounds.Height - 20, 18, CardPainter.Muted, Width - 80, SKTextAlign.Center);
        return card.ToPng();
    }

    private static void Row(CardPainter card, int position, Recommendation item, byte[]? cover, MapDetail? detail, float y)
    {
        card.Rect(new SKRect(24, y, Width - 24, y + RowHeight), CardPainter.Panel, 18);
        card.Cover(cover, new SKRect(24, y, 224, y + RowHeight), 18);
        card.Dot(new SKPoint(56, y + 32), 22, CardPainter.Pink);
        card.Text(position.ToString(CardPainter.Culture), 56, y + 41, 25, CardPainter.Background, 30, SKTextAlign.Center,
            bold: true);

        var hasSong = !string.IsNullOrWhiteSpace(item.Song);
        card.Text(hasSong ? item.Song! : Fallback(item.Title, "Mapa não informado"), 248, y + 44, 28, CardPainter.Ink, 384,
            bold: true);
        card.Text(hasSong ? Fallback(item.Artist, "Artista não informado") : "", 248, y + 74, 20, CardPainter.Muted, 384);
        card.Text($"{Fallback(item.Version, "Dificuldade não informada")} · por {Fallback(item.Creator, "autor não informado")}",
            248, y + 102, 20, CardPainter.Muted, 384);

        var x = 248f;
        var status = StatusLabel(item.Status);
        foreach (var axis in Trains(item).Take(status is null ? 2 : 1))
            x = card.Tag($"Treina {CardPainter.Label(axis)}", x, y + 120, 34, SkillChartData.AxisColor(axis)) + 10;
        if (status is not null)
            card.Tag(status, x, y + 120, 34, CardPainter.Muted);

        card.Star(new SKPoint(664, y + 56), 15, CardPainter.Gold);
        card.Text(item.Sr is >= 0 and <= 100 ? CardPainter.Number(item.Sr) : "—", 686, y + 68, 34, CardPainter.Ink, 96,
            bold: true);
        card.Tag(ModLabel(item.Variant), 650, y + 82, 32, item.Variant is null or "NM" ? CardPainter.Muted : CardPainter.Pink);

        Ratio(card, "PRECISÃO", item.Predicted?.EstAcc, 796, y, CardPainter.Blue);
        Ratio(card, "FC", item.Predicted?.FcProb, 904, y, CardPainter.Pink);

        card.Clock(new SKPoint(806, y + 137), 10, CardPainter.Gold);
        card.Text(Length(detail?.LengthS) ?? "—", 824, y + 145, 24, CardPainter.Ink, 74, bold: true);
        if (detail?.Bpm is > 0 and < 10_000)
            card.Text($"{detail.Bpm.Value.ToString("N0", CardPainter.Culture)} BPM", 904, y + 145, 21, CardPainter.Muted, 150);

        var points = AwardsPp(item) && item.Predicted?.ExpectedPp is >= 0 and <= 100_000 ? item.Predicted.ExpectedPp : null;
        card.Text("PP", 1056, y + 36, 17, CardPainter.Muted, 60, SKTextAlign.Right);
        card.Text(points?.ToString("N0", CardPainter.Culture) ?? "—", 1056, y + 74, 34, CardPainter.Ink, 74,
            SKTextAlign.Right, bold: true);
        if (points is not null && item.Predicted!.PpGain is >= 0.5 and <= 100_000)
            card.Pill($"+{item.Predicted.PpGain.Value.ToString("N0", CardPainter.Culture)}", 1056, y + 88, 30, CardPainter.Gold);
    }

    /// <summary>Formats the drain time as m:ss, or null when it is missing or absurd.</summary>
    public static string? Length(double? seconds)
    {
        if (seconds is not (> 0 and < 36_000)) return null;
        var total = (int)Math.Round(seconds.Value);
        return $"{total / 60}:{total % 60:00}";
    }

    private static void Ratio(CardPainter card, string label, double? value, float x, float y, SKColor color)
    {
        var valid = value is >= 0 and <= 1;
        card.Text(label, x, y + 36, 17, CardPainter.Muted, 100);
        card.Text(valid ? value!.Value.ToString("P0", CardPainter.Culture) : "—", x, y + 74, 34, CardPainter.Ink, 96, bold: true);
        card.Bar(new SKRect(x, y + 92, x + 84, y + 102), valid ? value!.Value * 100 : 0, color);
    }

    private static string? StatusLabel(int? status) => status switch
    {
        3 => "Qualificado · sem PP",
        4 => "Loved · sem PP",
        0 or -1 or -2 => "Sem ranking · sem PP",
        _ => null
    };

    /// <summary>Besides mods, the API suggests custom speeds as "@1.15".</summary>
    public static string ModLabel(string? variant) => string.IsNullOrWhiteSpace(variant) ? "—"
        : variant.StartsWith('@') ? variant[1..].Replace('.', ',') + "x" : variant;

    private static string Fallback(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;
}
