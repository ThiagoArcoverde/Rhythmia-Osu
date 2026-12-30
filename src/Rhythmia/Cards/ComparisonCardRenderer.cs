using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

public sealed record ComparisonRow(string Axis, double? First, double? Second, double? FirstTop, double? SecondTop);

/// <summary>Overlaid radar and per-skill table for two players.</summary>
public static class ComparisonCardRenderer
{
    private const int Width = 1480;
    private const int RowHeight = 46;
    private const int MaximumRows = 32;
    private const float Radius = 215;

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

    public static byte[] Render(string firstName, SkillSummary first, string secondName, SkillSummary second)
    {
        var rows = Rows(first, second);
        if (rows.Count > MaximumRows)
            throw new ArgumentException($"Há habilidades demais para um cartão legível (limite: {MaximumRows}).");
        var height = Math.Max(860, 340 + rows.Count * RowHeight + 70);
        using var card = new CardPainter(Width, height);

        card.Rect(new SKRect(24, 24, Width - 24, 180), CardPainter.Panel);
        card.Text("RHYTHMIA", Width / 2f, 90, 34, CardPainter.Ink, 260, SKTextAlign.Center);
        card.Text("COMPARAÇÃO", Width / 2f, 124, 16, CardPainter.Muted, 260, SKTextAlign.Center);
        Player(card, firstName, first, 48, SKTextAlign.Left, CardPainter.Pink);
        Player(card, secondName, second, Width - 48, SKTextAlign.Right, CardPainter.Blue);

        card.Rect(new SKRect(24, 196, 760, height - 24), CardPainter.Panel);
        card.Text("SKILL RADAR", 48, 236, 22, CardPainter.Ink, 300);
        card.Text("Escala fixa · 0–100", 48, 264, 16, CardPainter.Muted, 300);
        // Only skills rated for both players go on the radar; a missing value is not a zero.
        var shared = rows.Where(row => row.First is not null && row.Second is not null).ToArray();
        var center = new SKPoint(392, 196 + (height - 220) / 2f + 20);
        if (shared.Length >= 3)
            Radar(card, shared, center);
        else
            card.Text("Radar indisponível · exige 3 habilidades em comum", center.X, center.Y, 20, CardPainter.Muted, 680,
                SKTextAlign.Center);

        card.Rect(new SKRect(776, 196, Width - 24, height - 24), CardPainter.Panel);
        card.Text("HABILIDADE", 800, 244, 16, CardPainter.Muted, 220);
        card.Text(firstName, 1140, 244, 16, CardPainter.Pink, 130, SKTextAlign.Right);
        card.Text(secondName, 1290, 244, 16, CardPainter.Blue, 130, SKTextAlign.Right);
        card.Text("DIFERENÇA", 1432, 244, 16, CardPainter.Muted, 130, SKTextAlign.Right);
        if (rows.Count == 0)
            card.Text("Avaliações indisponíveis", 800, 300, 20, CardPainter.Muted, 600);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var y = 296 + i * RowHeight;
            card.Line(new SKPoint(800, y - 29), new SKPoint(1432, y - 29), CardPainter.Grid);
            card.Text(CardPainter.Label(row.Axis), 800, y, 18, CardPainter.Ink, 220);
            card.Text(CardPainter.Number(row.First), 1140, y, 20,
                row.First > row.Second ? CardPainter.Pink : CardPainter.Ink, 130, SKTextAlign.Right);
            card.Text(CardPainter.Number(row.Second), 1290, y, 20,
                row.Second > row.First ? CardPainter.Blue : CardPainter.Ink, 130, SKTextAlign.Right);
            var difference = row.First - row.Second;
            card.Text(difference is null ? "—" : CardPainter.Number(Math.Abs(difference.Value)), 1432, y, 18,
                difference > 0 ? CardPainter.Pink : difference < 0 ? CardPainter.Blue : CardPainter.Muted, 130,
                SKTextAlign.Right);
        }
        card.Text("A diferença usa a cor de quem está à frente · — indica valor indisponível", 800, height - 48, 14,
            CardPainter.Muted, 640);
        return card.ToPng();
    }

    private static void Player(CardPainter card, string name, SkillSummary skills, float x, SKTextAlign align, SKColor color)
    {
        var overall = SkillChartData.IsScore(skills.Overall) ? CardPainter.Number(skills.Overall) : "indisponível";
        var top = SkillChartData.IsScore(skills.OverallTopPercent)
            ? $" · top {CardPainter.Number(skills.OverallTopPercent)}%" : "";
        card.Text(name, x, 80, 34, color, 520, align);
        card.Text($"OVERALL {overall}{top}", x, 130, 24, CardPainter.Ink, 520, align);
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
        // Beyond this the labels would collide; the table still lists every skill.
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
