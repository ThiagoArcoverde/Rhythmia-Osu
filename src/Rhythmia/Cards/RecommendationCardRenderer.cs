using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>One row per suggested beatmap: cover, difficulty, estimates and the skill it trains.</summary>
public static class RecommendationCardRenderer
{
    public const int Maximum = 5;
    private const int Width = 1480;
    private const int RowTop = 190;
    private const int RowHeight = 148;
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
        byte[]? avatar = null, IReadOnlyDictionary<long, byte[]>? covers = null)
    {
        ArgumentOutOfRangeException.ThrowIfZero(items.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(items.Count, Maximum);
        using var card = new CardPainter(Width, RowTop + items.Count * (RowHeight + RowGap) + 44);
        card.Header(new SKRect(24, 24, Width - 24, 164), 1010);
        card.Avatar(avatar, new SKRect(44, 42, 148, 146), CardPainter.Pink);
        card.Text(username, 176, 92, 42, CardPainter.Ink, 690, bold: true);
        card.Text(criteria, 176, 128, 18, CardPainter.Muted, 690);
        card.Text("RHYTHMIA", Width - 52, 92, 36, CardPainter.Pink, 300, SKTextAlign.Right, bold: true);
        card.Text("MAPAS PARA VOCÊ", Width - 52, 126, 15, CardPainter.Muted, 300, SKTextAlign.Right);

        for (var i = 0; i < items.Count; i++)
        {
            var cover = items[i].SetId is { } set ? covers?.GetValueOrDefault(set) : null;
            Row(card, i + 1, items[i], cover, RowTop + i * (RowHeight + RowGap));
        }
        card.Text("Estrelas já consideram o mod · precisão, chance de FC e PP são estimativas da API", Width / 2f,
            card.Canvas.DeviceClipBounds.Height - 22, 15, CardPainter.Muted, Width - 80, SKTextAlign.Center);
        return card.ToPng();
    }

    private static void Row(CardPainter card, int position, Recommendation item, byte[]? cover, float y)
    {
        var bounds = new SKRect(24, y, Width - 24, y + RowHeight);
        card.Rect(bounds, CardPainter.Panel, 18);
        card.Cover(cover, new SKRect(24, y, 264, y + RowHeight), 18);
        card.Dot(new SKPoint(56, y + 32), 20, CardPainter.Pink);
        card.Text(position.ToString(CardPainter.Culture), 56, y + 40, 22, CardPainter.Background, 30, SKTextAlign.Center,
            bold: true);

        var hasSong = !string.IsNullOrWhiteSpace(item.Song);
        card.Text(hasSong ? item.Song! : Fallback(item.Title, "Mapa não informado"), 292, y + 42, 25, CardPainter.Ink, 560,
            bold: true);
        card.Text(hasSong ? Fallback(item.Artist, "Artista não informado") : "", 292, y + 68, 16, CardPainter.Muted, 560);
        card.Text($"{Fallback(item.Version, "Dificuldade não informada")} · por {Fallback(item.Creator, "autor não informado")}",
            292, y + 92, 16, CardPainter.Muted, 560);

        var x = 292f;
        foreach (var axis in Trains(item))
            x = card.Tag($"Treina {CardPainter.Label(axis)}", x, y + 108, 26, SkillChartData.AxisColor(axis)) + 10;
        if (StatusLabel(item.Status) is { } status)
            card.Tag(status, x, y + 108, 26, CardPainter.Muted);

        card.Star(new SKPoint(898, y + 54), 14, CardPainter.Gold);
        card.Text(item.Sr is >= 0 and <= 100 ? CardPainter.Number(item.Sr) : "—", 920, y + 65, 32, CardPainter.Ink, 110,
            bold: true);
        card.Tag(ModLabel(item.Variant), 884, y + 86, 28, item.Variant is null or "NM" ? CardPainter.Muted : CardPainter.Pink);

        Ratio(card, "PRECISÃO", item.Predicted?.EstAcc, 1050, y, CardPainter.Blue);
        Ratio(card, "CHANCE DE FC", item.Predicted?.FcProb, 1194, y, CardPainter.Pink);

        var points = AwardsPp(item) && item.Predicted?.ExpectedPp is >= 0 and <= 100_000 ? item.Predicted.ExpectedPp : null;
        card.Text("PP", 1432, y + 38, 13, CardPainter.Muted, 90, SKTextAlign.Right);
        card.Text(points?.ToString("N0", CardPainter.Culture) ?? "—", 1432, y + 76, 32, CardPainter.Ink, 94,
            SKTextAlign.Right, bold: true);
        if (points is not null && item.Predicted!.PpGain is >= 0.5 and <= 100_000)
            card.Pill($"+{item.Predicted.PpGain.Value.ToString("N0", CardPainter.Culture)}", 1432, y + 92, 26, CardPainter.Gold);
    }

    private static void Ratio(CardPainter card, string label, double? value, float x, float y, SKColor color)
    {
        var valid = value is >= 0 and <= 1;
        card.Text(label, x, y + 38, 13, CardPainter.Muted, 130);
        card.Text(valid ? value!.Value.ToString("P0", CardPainter.Culture) : "—", x, y + 76, 32, CardPainter.Ink, 120, bold: true);
        card.Bar(new SKRect(x, y + 98, x + 116, y + 108), valid ? value!.Value * 100 : 0, color);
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
