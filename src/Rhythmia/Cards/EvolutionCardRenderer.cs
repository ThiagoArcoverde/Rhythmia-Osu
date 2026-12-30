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
    private const int GridTop = 604;

    public static byte[] Render(string username, EvolutionChartData chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        if (!chart.HasEnoughHistory)
            throw new ArgumentException("Histórico insuficiente para o cartão de evolução.", nameof(chart));
        var (start, end) = (chart.Start!.Value, chart.End!.Value);
        var rows = (chart.Skills.Count + Columns - 1) / Columns;
        using var card = new CardPainter(Width, GridTop + rows * (PanelHeight + PanelGap) + 52);

        card.Rect(new SKRect(24, 24, Width - 24, 132), CardPainter.Panel);
        card.Text(username, 48, 78, 34, CardPainter.Ink, 900);
        card.Text($"{Date(start)} a {Date(end)} · {chart.PlayCount.ToString("N0", CardPainter.Culture)} jogadas que elevaram o teto",
            48, 112, 18, CardPainter.Muted, 900);
        card.Text("RHYTHMIA", Width - 48, 78, 34, CardPainter.Pink, 300, SKTextAlign.Right);
        card.Text("SUA EVOLUÇÃO", Width - 48, 112, 16, CardPainter.Muted, 300, SKTextAlign.Right);

        card.Rect(new SKRect(24, 148, Width - 24, GridTop - 20), CardPainter.Panel);
        card.Text("OVERALL", 48, 186, 22, CardPainter.Pink, 200);
        if (chart.Overall.Count > 0)
            card.Text(Change(chart.Overall[0].Value, chart.Overall[^1].Value), Width - 48, 188, 24, CardPainter.Ink, 600,
                SKTextAlign.Right);
        var plot = new SKRect(92, 216, Width - 56, 536);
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
            card.Text(CardPainter.Label(skill.Axis), x + 16, y + 30, 18, color, PanelWidth - 32);
            card.Text(Change(skill.First, skill.Last), x + 16, y + 56, 15, CardPainter.Ink, PanelWidth - 32);
            var area = new SKRect(x + 16, y + 72, x + PanelWidth - 16, y + PanelHeight - 16);
            foreach (var value in new[] { 0, 50, 100 })
            {
                var line = area.Bottom - area.Height * value / 100;
                card.Line(new SKPoint(area.Left, line), new SKPoint(area.Right, line), CardPainter.Grid);
            }
            DrawSeries(card, skill.Points, area, start, end, color, 2.5f);
        }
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
        card.Path(path, color, width, closed: false);
    }

    private static string Change(double first, double last)
    {
        var delta = last - first;
        return $"{CardPainter.Number(first)} → {CardPainter.Number(last)}  ({(delta >= 0 ? "+" : "")}{CardPainter.Number(delta)})";
    }

    private static string Date(DateTimeOffset value) => value.UtcDateTime.ToString("MM/yyyy", CardPainter.Culture);
}
