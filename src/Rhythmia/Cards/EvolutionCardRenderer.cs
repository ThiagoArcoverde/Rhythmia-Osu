using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>Overall timeline plus one small chart per skill, all on the fixed 0–100 scale.</summary>
public static class EvolutionCardRenderer
{
    private const int Width = 1480;
    private const int Columns = 4;
    private const int PanelWidth = 340;
    private const int PanelHeight = 190;
    private const int PanelGap = 16;
    private const int GridTop = 636;

    public static byte[] Render(string username, EvolutionChartData chart, byte[]? avatar = null)
    {
        ArgumentNullException.ThrowIfNull(chart);
        if (!chart.HasEnoughHistory)
            throw new ArgumentException("Histórico insuficiente para o cartão de evolução.", nameof(chart));
        var (start, end) = (chart.Start!.Value, chart.End!.Value);
        var rows = (chart.Skills.Count + Columns - 1) / Columns;
        using var card = new CardPainter(Width, GridTop + rows * (PanelHeight + PanelGap) + 52);

        card.Header(new SKRect(24, 24, Width - 24, 164), 1010);
        card.Avatar(avatar, new SKRect(44, 42, 148, 146), CardPainter.Pink);
        card.Text(username, 176, 92, 42, CardPainter.Ink, 690, bold: true);
        card.Text($"{Date(start)} a {Date(end)} · {chart.PlayCount.ToString("N0", CardPainter.Culture)} jogadas que elevaram o teto",
            176, 128, 18, CardPainter.Muted, 690);
        card.Text("RHYTHMIA", Width - 52, 92, 36, CardPainter.Pink, 300, SKTextAlign.Right, bold: true);
        card.Text("SUA EVOLUÇÃO", Width - 52, 126, 15, CardPainter.Muted, 300, SKTextAlign.Right);

        card.SectionTitle("OVERALL", 48, 218);
        if (chart.Overall.Count > 0)
        {
            var (first, last) = (chart.Overall[0].Value, chart.Overall[^1].Value);
            card.Text(CardPainter.Number(last), Width - 56, 226, 40, CardPainter.Ink, 200, SKTextAlign.Right, bold: true);
            card.Pill(Gain(first, last), Width - 200, 196, 32, CardPainter.Pink);
        }
        var plot = new SKRect(92, 252, Width - 56, 572);
        for (var value = 0; value <= 100; value += 25)
        {
            var y = plot.Bottom - plot.Height * value / 100;
            card.Line(new SKPoint(plot.Left, y), new SKPoint(plot.Right, y), CardPainter.Grid);
            card.Text(value.ToString(CardPainter.Culture), plot.Left - 12, y + 5, 14, CardPainter.Muted, 40, SKTextAlign.Right);
        }
        DrawSeries(card, chart.Overall, plot, start, end, CardPainter.Pink, 3);
        card.Text(Date(start), plot.Left, plot.Bottom + 28, 14, CardPainter.Muted, 200);
        card.Text(Date(start + (end - start) / 2), plot.MidX, plot.Bottom + 28, 14, CardPainter.Muted, 200, SKTextAlign.Center);
        card.Text(Date(end), plot.Right, plot.Bottom + 28, 14, CardPainter.Muted, 200, SKTextAlign.Right);

        for (var i = 0; i < chart.Skills.Count; i++)
        {
            var skill = chart.Skills[i];
            var x = 24 + i % Columns * (PanelWidth + PanelGap + 8);
            var y = GridTop + i / Columns * (PanelHeight + PanelGap);
            var color = SKColor.Parse(skill.Color);
            card.Rect(new SKRect(x, y, x + PanelWidth, y + PanelHeight), CardPainter.Panel);
            card.Text(CardPainter.Label(skill.Axis), x + 16, y + 30, 18, color, 200, bold: true);
            card.Text($"começou em {CardPainter.Number(skill.First)}", x + 16, y + 54, 14, CardPainter.Muted, 180);
            card.Text(CardPainter.Number(skill.Last), x + PanelWidth - 16, y + 36, 26, CardPainter.Ink, 110, SKTextAlign.Right,
                bold: true);
            card.Pill(Gain(skill.First, skill.Last), x + PanelWidth - 16, y + 45, 22, color);
            var area = new SKRect(x + 16, y + 80, x + PanelWidth - 16, y + PanelHeight - 16);
            foreach (var value in new[] { 0, 50, 100 })
            {
                var line = area.Bottom - area.Height * value / 100;
                card.Line(new SKPoint(area.Left, line), new SKPoint(area.Right, line), CardPainter.Grid);
            }
            DrawSeries(card, skill.Points, area, start, end, color, 2.5f);
        }
        if (chart.Skills.Count % Columns != 0)
            Highlight(card, chart, chart.Skills.Count % Columns, GridTop + (rows - 1) * (PanelHeight + PanelGap));
        card.Text("Teto comprovado por jogadas · escala fixa 0–100 · as linhas começam no valor inicial informado pela API",
            Width / 2f, card.Canvas.DeviceClipBounds.Height - 20, 15, CardPainter.Muted, Width - 80, SKTextAlign.Center);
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
        var color = SKColor.Parse(best.Color);
        var x = 24 + column * (PanelWidth + PanelGap + 8);
        card.Header(new SKRect(x, y, Width - 24, y + PanelHeight), Width - 60);
        card.Text("MAIOR EVOLUÇÃO", x + 24, y + 48, 16, CardPainter.Muted, PanelWidth - 48);
        card.Text(CardPainter.Label(best.Axis), x + 24, y + 92, 30, color, PanelWidth - 48, bold: true);
        card.Text(Gain(best.First, best.Last), x + 24, y + 148, 46, CardPainter.Ink, PanelWidth - 48, bold: true);
    }

    private static string Gain(double first, double last) =>
        $"{(last >= first ? "+" : "")}{CardPainter.Number(last - first)}";

    private static string Date(DateTimeOffset value) => value.UtcDateTime.ToString("MM/yyyy", CardPainter.Culture);
}
