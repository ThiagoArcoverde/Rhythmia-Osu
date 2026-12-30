using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>Overall timeline plus one small chart per skill, all on the fixed 0–100 scale.</summary>
public static class EvolutionCardRenderer
{
    private const int Width = CardPainter.Width;
    private const int Columns = 3;
    private const int PanelWidth = 342;
    private const int PanelHeight = 160;
    private const int PanelGap = 14;
    private const int GridTop = 582;

    public static byte[] Render(string username, EvolutionChartData chart, byte[]? avatar = null)
    {
        ArgumentNullException.ThrowIfNull(chart);
        if (!chart.HasEnoughHistory)
            throw new ArgumentException("Histórico insuficiente para o cartão de evolução.", nameof(chart));
        var (start, end) = (chart.Start!.Value, chart.End!.Value);
        var rows = (chart.Skills.Count + Columns - 1) / Columns;
        using var card = new CardPainter(GridTop + rows * (PanelHeight + PanelGap) + 40);

        card.Hero(username, $"{Date(start)} a {Date(end)} · {chart.PlayCount.ToString("N0", CardPainter.Culture)} jogadas que elevaram o teto",
            avatar);
        card.SectionTitle("OVERALL", 40, 214);
        if (chart.Overall.Count > 0)
        {
            var (first, last) = (chart.Overall[0].Value, chart.Overall[^1].Value);
            card.Text(CardPainter.Number(last), Width - 40, 220, 40, CardPainter.Ink, 200, SKTextAlign.Right, bold: true);
            card.Pill(Gain(first, last), Width - 180, 190, 32, CardPainter.Pink);
        }
        card.Box(new SKRect(24, 236, Width - 24, 516));
        var plot = new SKRect(86, 260, Width - 50, 468);
        for (var value = 0; value <= 100; value += 25)
        {
            var y = plot.Bottom - plot.Height * value / 100;
            card.Line(new SKPoint(plot.Left, y), new SKPoint(plot.Right, y), CardPainter.Grid);
            card.Text(value.ToString(CardPainter.Culture), plot.Left - 12, y + 6, 17, CardPainter.Muted, 40, SKTextAlign.Right);
        }
        DrawSeries(card, chart.Overall, plot, start, end, CardPainter.Pink, 3);
        card.Text(Date(start), plot.Left, plot.Bottom + 32, 17, CardPainter.Muted, 200);
        card.Text(Date(start + (end - start) / 2), plot.MidX, plot.Bottom + 32, 17, CardPainter.Muted, 200, SKTextAlign.Center);
        card.Text(Date(end), plot.Right, plot.Bottom + 32, 17, CardPainter.Muted, 200, SKTextAlign.Right);

        card.SectionTitle("POR HABILIDADE", 40, GridTop - 22);
        for (var i = 0; i < chart.Skills.Count; i++)
        {
            var skill = chart.Skills[i];
            var x = 24 + i % Columns * (PanelWidth + 13);
            var y = GridTop + i / Columns * (PanelHeight + PanelGap);
            var color = SkillChartData.AxisColor(skill.Axis);
            card.Box(new SKRect(x, y, x + PanelWidth, y + PanelHeight));
            card.Text(CardPainter.Label(skill.Axis), x + 18, y + 34, 21, color, 190, bold: true);
            card.Text($"começou em {CardPainter.Number(skill.First)}", x + 18, y + 59, 17, CardPainter.Muted, 190);
            card.Text(CardPainter.Number(skill.Last), x + PanelWidth - 18, y + 38, 28, CardPainter.Ink, 110, SKTextAlign.Right,
                bold: true);
            card.Pill(Gain(skill.First, skill.Last), x + PanelWidth - 18, y + 46, 25, color);
            var area = new SKRect(x + 18, y + 80, x + PanelWidth - 18, y + PanelHeight - 16);
            foreach (var value in new[] { 0, 50, 100 })
            {
                var line = area.Bottom - area.Height * value / 100;
                card.Line(new SKPoint(area.Left, line), new SKPoint(area.Right, line), CardPainter.Grid);
            }
            DrawSeries(card, skill.Points, area, start, end, color, 2.5f);
        }
        if (chart.Skills.Count % Columns != 0)
            Highlight(card, chart, chart.Skills.Count % Columns, GridTop + (rows - 1) * (PanelHeight + PanelGap));
        card.Text("Teto comprovado por jogadas · escala fixa 0–100 · linhas partem do valor inicial da API",
            Width / 2f, card.Canvas.DeviceClipBounds.Height - 16, 18, CardPainter.Muted, Width - 80, SKTextAlign.Center);
        return card.ToPng();
    }

    private static void DrawSeries(CardPainter card, IReadOnlyList<EvolutionPoint> points, SKRect area,
        DateTimeOffset start, DateTimeOffset end, SKColor color, float width)
    {
        if (points.Count == 0) return;
        var span = (end - start).TotalSeconds;
        SKPoint Position(DateTimeOffset at, double value) => new(
            area.Left + (float)(area.Width * Math.Clamp((at - start).TotalSeconds / span, 0, 1)),
            area.Bottom - (float)(area.Height * value / SkillChartData.Maximum));

        // A proven ceiling holds until the next play raises it, so the line moves in steps.
        var path = new List<SKPoint> { Position(points[0].At, points[0].Value) };
        for (var i = 1; i < points.Count; i++)
        {
            path.Add(Position(points[i].At, points[i - 1].Value));
            path.Add(Position(points[i].At, points[i].Value));
        }
        path.Add(Position(end, points[^1].Value));
        card.Area(path, area, color);
        card.Path(path, color, width, closed: false);
        card.Dot(path[^1], width + 1.5f, color);
    }

    /// <summary>Uses the free space of the last row for the skill that grew the most.</summary>
    private static void Highlight(CardPainter card, EvolutionChartData chart, int column, float y)
    {
        var best = chart.Skills.MaxBy(skill => skill.Last - skill.First)!;
        var color = SkillChartData.AxisColor(best.Axis);
        var x = 24 + column * (PanelWidth + 13);
        card.Header(new SKRect(x, y, Width - 24, y + PanelHeight), Width - 60);
        card.Text("MAIOR EVOLUÇÃO", x + 24, y + 42, 18, CardPainter.Muted, PanelWidth - 48);
        card.Text(CardPainter.Label(best.Axis), x + 24, y + 82, 30, color, PanelWidth - 48, bold: true);
        card.Text(Gain(best.First, best.Last), x + 24, y + 134, 46, CardPainter.Ink, PanelWidth - 48, bold: true);
    }

    private static string Gain(double first, double last) =>
        $"{(last >= first ? "+" : "")}{CardPainter.Number(last - first)}";

    private static string Date(DateTimeOffset value) => value.UtcDateTime.ToString("MM/yyyy", CardPainter.Culture);
}
