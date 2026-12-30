using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

public sealed record ComparisonRow(string Axis, double? First, double? Second, double? FirstTop, double? SecondTop);

/// <summary>Overlaid radar and per-skill head-to-head bars for two players.</summary>
public static class ComparisonCardRenderer
{
    private const int Width = 1480;
    private const int RowHeight = 50;
    private const int MaximumRows = 32;
    private const float Radius = 225;
    private const int HeaderBottom = 204;

    public static IReadOnlyList<ComparisonRow> Rows(SkillSummary first, SkillSummary second)
    {
        static Dictionary<string, ChartRating> Index(SkillSummary skills) => new SkillChartData(skills).Axes
            .GroupBy(rating => rating.Axis, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var left = Index(first);
        var right = Index(second);
        return left.Keys.Union(right.Keys).OrderBy(SkillCardRenderer.RadarAxisOrder).ThenBy(axis => axis, StringComparer.Ordinal)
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
        var height = Math.Max(860, 330 + rows.Count * RowHeight + 150);
        using var card = new CardPainter(Width, height);

        card.Header(new SKRect(24, 24, Width - 24, HeaderBottom), Width / 2f,
            [SKColor.Parse("#6a2048"), SKColor.Parse("#241728"), SKColor.Parse("#2c3f7a")]);
        card.Text("VS", Width / 2f, 130, 46, CardPainter.Ink, 200, SKTextAlign.Center, bold: true);
        card.Text("RHYTHMIA", Width / 2f, 188, 15, CardPainter.Pink, 260, SKTextAlign.Center, bold: true);
        Player(card, firstName, first, firstAvatar, new SKRect(52, 52, 176, 176), CardPainter.Pink, onLeft: true);
        Player(card, secondName, second, secondAvatar, new SKRect(Width - 176, 52, Width - 52, 176), CardPainter.Blue,
            onLeft: false);

        card.SectionTitle("SKILL RADAR", 48, 256);
        card.Text("Escala fixa · 0–100", 64, 284, 15, CardPainter.Muted, 300);
        // Only skills rated for both players go on the radar; a missing value is not a zero.
        var shared = rows.Where(row => row.First is not null && row.Second is not null).ToArray();
        var center = new SKPoint(392, HeaderBottom + (height - HeaderBottom) / 2f + 24);
        if (shared.Length >= 3)
            Radar(card, shared, center);
        else
            card.Text("Radar indisponível · exige 3 habilidades em comum", center.X, center.Y, 20, CardPainter.Muted, 680,
                SKTextAlign.Center);

        card.SectionTitle("HABILIDADES", 800, 256);
        if (rows.Count == 0)
            card.Text("Avaliações indisponíveis", 800, 316, 20, CardPainter.Muted, 600);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var y = 316 + i * RowHeight;
            Side(row.First, row.First > row.Second, 800, SKTextAlign.Left, new SKRect(880, y - 13, 1028, y - 1),
                CardPainter.Pink, fromRight: true);
            Side(row.Second, row.Second > row.First, 1432, SKTextAlign.Right, new SKRect(1204, y - 13, 1352, y - 1),
                CardPainter.Blue, fromRight: false);
            card.Text(CardPainter.Label(row.Axis), 1116, y - 4, 17, CardPainter.Ink, 164, SKTextAlign.Center);
            var difference = row.First - row.Second;
            card.Text(difference is null ? "—" : $"{CardPainter.Number(Math.Abs(difference.Value))}", 1116, y + 13, 13,
                difference > 0 ? CardPainter.Pink : difference < 0 ? CardPainter.Blue : CardPainter.Muted, 164,
                SKTextAlign.Center);
        }
        Score(card, rows, 316 + rows.Count * RowHeight + 24);
        card.Text("A diferença usa a cor de quem está à frente · — indica valor indisponível", 1116, height - 28, 14,
            CardPainter.Muted, 640, SKTextAlign.Center);
        return card.ToPng();

        void Side(double? value, bool ahead, float textX, SKTextAlign align, SKRect track, SKColor color, bool fromRight)
        {
            card.Text(CardPainter.Number(value), textX, track.Bottom + 2, 20, ahead ? color : CardPainter.Ink, 76, align,
                bold: ahead);
            card.Bar(track, value ?? 0, color, fromRight);
        }
    }

    private static void Player(CardPainter card, string name, SkillSummary skills, byte[]? avatar, SKRect frame,
        SKColor color, bool onLeft)
    {
        var align = onLeft ? SKTextAlign.Left : SKTextAlign.Right;
        var x = onLeft ? frame.Right + 26 : frame.Left - 26;
        var hasOverall = SkillChartData.IsScore(skills.Overall);
        var top = SkillChartData.IsScore(skills.OverallTopPercent)
            ? $" · TOP {SkillCardRenderer.Percent(skills.OverallTopPercent)}" : "";
        card.Avatar(avatar, frame, color);
        card.Text(name, x, 84, 34, CardPainter.Ink, 390, align, bold: true);
        card.Text(hasOverall ? CardPainter.Number(skills.Overall) : "Indisponível", x, 138, hasOverall ? 46 : 28, color, 390,
            align, bold: true);
        card.Text($"OVERALL{top}", x, 170, 17, CardPainter.Muted, 390, align);
    }

    private static void Score(CardPainter card, IReadOnlyList<ComparisonRow> rows, float y)
    {
        var first = rows.Count(row => row.First > row.Second);
        var second = rows.Count(row => row.Second > row.First);
        if (first + second == 0) return;
        card.Text("HABILIDADES À FRENTE", 1116, y, 14, CardPainter.Muted, 400, SKTextAlign.Center);
        card.Text(first.ToString(CardPainter.Culture), 800, y + 34, 32, CardPainter.Pink, 60, bold: true);
        card.Text(second.ToString(CardPainter.Culture), 1432, y + 34, 32, CardPainter.Blue, 60, SKTextAlign.Right, bold: true);
        const float left = 860, right = 1372, gap = 4;
        var split = left + (right - left) * first / (first + second);
        if (first > 0)
            card.Rect(new SKRect(left, y + 16, second > 0 ? split - gap : right, y + 32), CardPainter.Pink, 8);
        if (second > 0)
            card.Rect(new SKRect(first > 0 ? split + gap : left, y + 16, right, y + 32), CardPainter.Blue, 8);
    }

    private static void Radar(CardPainter card, IReadOnlyList<ComparisonRow> rows, SKPoint center)
    {
        SKPoint Point(int i, double value)
        {
            var angle = -Math.PI / 2 + 2 * Math.PI * i / rows.Count;
            return new SKPoint(center.X + (float)(Math.Cos(angle) * Radius * value / 100),
                center.Y + (float)(Math.Sin(angle) * Radius * value / 100));
        }
        SKPoint[] Ring(Func<int, double> value) =>
            Enumerable.Range(0, rows.Count).Select(i => Point(i, value(i))).ToArray();
        for (var ring = 1; ring <= 5; ring++)
            card.Path(Ring(_ => ring * 20), CardPainter.Grid, 1, closed: true);
        for (var i = 0; i < rows.Count; i++)
            card.Line(center, Point(i, 100), CardPainter.Grid);
        card.Path(Ring(i => rows[i].First!.Value), CardPainter.Pink, 3, closed: true, fillAlpha: 55);
        card.Path(Ring(i => rows[i].Second!.Value), CardPainter.Blue, 3, closed: true, fillAlpha: 55);
        for (var i = 0; i < rows.Count; i++)
        {
            card.Dot(Point(i, rows[i].First!.Value), 4, CardPainter.Pink);
            card.Dot(Point(i, rows[i].Second!.Value), 4, CardPainter.Blue);
        }
        // Beyond this the labels would collide; the bars still list every skill.
        if (rows.Count > 16) return;
        for (var i = 0; i < rows.Count; i++)
        {
            var label = Point(i, 112);
            var horizontal = Math.Cos(-Math.PI / 2 + 2 * Math.PI * i / rows.Count);
            var align = Math.Abs(horizontal) < 0.01 ? SKTextAlign.Center
                : horizontal > 0 ? SKTextAlign.Left : SKTextAlign.Right;
            card.Text(CardPainter.Label(rows[i].Axis), label.X, label.Y + 6, 16, CardPainter.Ink, 120, align);
        }
    }
}
