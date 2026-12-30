using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

public sealed record ComparisonRow(string Axis, double? First, double? Second, double? FirstTop, double? SecondTop);

/// <summary>Overlaid radar and per-skill head-to-head bars for two players.</summary>
public static class ComparisonCardRenderer
{
    private const int Top = 274;
    private const int RowHeight = 54;
    private const int MaximumRows = 32;
    private const float Center = 837;

    public static IReadOnlyList<ComparisonRow> Rows(SkillSummary first, SkillSummary second)
    {
        static Dictionary<string, ChartRating> Index(SkillSummary skills) => new SkillChartData(skills).Axes
            .GroupBy(rating => rating.Axis, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var left = Index(first);
        var right = Index(second);
        return left.Keys.Union(right.Keys).OrderBy(CardTheme.RadarAxisOrder).ThenBy(axis => axis, StringComparer.Ordinal)
            .Select(axis =>
            {
                var a = left.GetValueOrDefault(axis);
                var b = right.GetValueOrDefault(axis);
                return new ComparisonRow(axis, a?.Value, b?.Value, a?.TopPercent, b?.TopPercent);
            }).ToArray();
    }

    public static byte[] Render(string firstName, SkillSummary first, string secondName, SkillSummary second,
        byte[]? firstAvatar = null, byte[]? secondAvatar = null)
    {
        var rows = Rows(first, second);
        if (rows.Count > MaximumRows)
            throw new ArgumentException($"Há habilidades demais para um cartão legível (limite: {MaximumRows}).");
        const int width = CardPainter.Width;
        var bottom = Top + Math.Max(620, 32 + rows.Count * RowHeight);
        using var card = new CardPainter(bottom + 52);

        card.Header(new SKRect(24, 24, width - 24, 204), width / 2f,
            [SKColor.Parse("#6a2048"), SKColor.Parse("#241728"), SKColor.Parse("#2c3f7a")]);
        card.Text("VS", width / 2f, 130, 46, CardPainter.Ink, 200, SKTextAlign.Center, bold: true);
        card.Text("RHYTHMIA", width / 2f, 186, 17, CardPainter.Pink, 260, SKTextAlign.Center, bold: true);
        Player(card, firstName, first, firstAvatar, new SKRect(52, 52, 176, 176), CardPainter.Pink, onLeft: true);
        Player(card, secondName, second, secondAvatar, new SKRect(width - 176, 52, width - 52, 176), CardPainter.Blue, onLeft: false);

        card.SectionTitle("SKILL RADAR", 40, Top - 22);
        var radar = new SKRect(24, Top, 584, bottom - 132);
        card.Box(radar);
        // Only skills rated for both players go on the radar; a missing value is not a zero.
        var shared = rows.Where(row => row.First is not null && row.Second is not null).ToArray();
        if (shared.Length >= 3)
            card.Radar(new SKPoint(radar.MidX, radar.MidY), 134, 16, radar,
                shared.Select(row => (CardPainter.Label(row.Axis), CardPainter.Light)).ToArray(),
                (shared.Select(row => row.First!.Value).ToArray(), CardPainter.Pink),
                (shared.Select(row => row.Second!.Value).ToArray(), CardPainter.Blue));
        else
            card.Text("Radar exige 3 habilidades em comum", radar.MidX, radar.MidY, 22, CardPainter.Muted, 520, SKTextAlign.Center);
        Score(card, rows, new SKRect(24, bottom - 118, 584, bottom));

        card.SectionTitle("HABILIDADES", 614, Top - 22);
        card.Box(new SKRect(598, Top, width - 24, bottom));
        if (rows.Count == 0)
            card.Text("Avaliações indisponíveis", Center, Top + 300, 22, CardPainter.Muted, 440, SKTextAlign.Center);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var y = Top + 42 + i * RowHeight;
            Side(row.First, row.First > row.Second, 622, SKTextAlign.Left, new SKRect(622, y + 11, 800, y + 22), CardPainter.Pink,
                fromRight: true);
            Side(row.Second, row.Second > row.First, 1052, SKTextAlign.Right, new SKRect(874, y + 11, 1052, y + 22), CardPainter.Blue,
                fromRight: false);
            card.Text(CardPainter.Label(row.Axis), Center, y, 20, CardPainter.Ink, 230, SKTextAlign.Center);
            var difference = row.First - row.Second;
            card.Text(difference is null ? "—" : CardPainter.Number(Math.Abs(difference.Value)), Center, y + 23, 17,
                difference > 0 ? CardPainter.Pink : difference < 0 ? CardPainter.Blue : CardPainter.Muted, 70, SKTextAlign.Center);

            void Side(double? value, bool ahead, float x, SKTextAlign align, SKRect track, SKColor color, bool fromRight)
            {
                card.Text(CardPainter.Number(value), x, y, 23, ahead ? color : CardPainter.Ink, 90, align, bold: ahead);
                card.Bar(track, value ?? 0, color, fromRight);
            }
        }
        card.Text("A diferença usa a cor de quem está à frente · — indica valor indisponível", width / 2f, bottom + 32, 18,
            CardPainter.Muted, 1000, SKTextAlign.Center);
        return card.ToPng();
    }

    private static void Player(CardPainter card, string name, SkillSummary skills, byte[]? avatar, SKRect frame,
        SKColor color, bool onLeft)
    {
        var align = onLeft ? SKTextAlign.Left : SKTextAlign.Right;
        var x = onLeft ? frame.Right + 24 : frame.Left - 24;
        var hasOverall = SkillChartData.IsScore(skills.Overall);
        var top = SkillChartData.IsScore(skills.OverallTopPercent) ? $" · TOP {CardTheme.Percent(skills.OverallTopPercent)}" : "";
        card.Avatar(avatar, frame);
        card.Text(name, x, 84, 32, CardPainter.Ink, 260, align, bold: true);
        card.Text(hasOverall ? CardPainter.Number(skills.Overall) : "—", x, 136, 46, color, 260, align, bold: true);
        card.Text($"OVERALL{top}", x, 170, 18, CardPainter.Muted, 260, align);
    }

    private static void Score(CardPainter card, IReadOnlyList<ComparisonRow> rows, SKRect bounds)
    {
        var first = rows.Count(row => row.First > row.Second);
        var second = rows.Count(row => row.Second > row.First);
        card.Box(bounds);
        card.Text("HABILIDADES À FRENTE", bounds.MidX, bounds.Top + 38, 18, CardPainter.Muted, 400, SKTextAlign.Center, bold: true);
        card.Text(first.ToString(CardPainter.Culture), bounds.Left + 24, bounds.Top + 90, 42, CardPainter.Pink, 60, bold: true);
        card.Text(second.ToString(CardPainter.Culture), bounds.Right - 24, bounds.Top + 90, 42, CardPainter.Blue, 60,
            SKTextAlign.Right, bold: true);
        var track = new SKRect(bounds.Left + 88, bounds.Top + 66, bounds.Right - 88, bounds.Top + 84);
        if (first + second == 0)
        {
            card.Rect(track, CardPainter.Track, 9);
            return;
        }
        const float gap = 4;
        var split = track.Left + track.Width * first / (first + second);
        if (first > 0)
            card.Rect(new SKRect(track.Left, track.Top, second > 0 ? split - gap : track.Right, track.Bottom), CardPainter.Pink, 9);
        if (second > 0)
            card.Rect(new SKRect(first > 0 ? split + gap : track.Left, track.Top, track.Right, track.Bottom), CardPainter.Blue, 9);
    }
}
