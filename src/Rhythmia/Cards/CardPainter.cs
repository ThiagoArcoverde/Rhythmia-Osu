using System.Globalization;
using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>Surface, palette and bounded text shared by the evolution and comparison cards.</summary>
internal sealed class CardPainter : IDisposable
{
    public static readonly SKColor Pink = SKColor.Parse("#ff68a5");
    public static readonly SKColor Blue = SKColor.Parse("#8fafff");
    public static readonly SKColor Ink = SKColor.Parse("#f5edf3");
    public static readonly SKColor Muted = SKColor.Parse("#b8a4b3");
    public static readonly SKColor Panel = SKColor.Parse("#2b192b");
    public static readonly SKColor Grid = SKColor.Parse("#514057");
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly SKSurface surface;
    private readonly SKTypeface typeface = SKTypeface.FromFamilyName("DejaVu Sans");
    private readonly SKFont font;
    public SKPaint Paint { get; } = new() { IsAntialias = true };
    public SKCanvas Canvas => surface.Canvas;

    public CardPainter(int width, int height)
    {
        surface = SKSurface.Create(new SKImageInfo(width, height))
            ?? throw new InvalidOperationException("Não foi possível criar o cartão.");
        font = new SKFont(typeface, 22);
        Canvas.Clear(SKColor.Parse("#17111d"));
    }

    public void Text(string value, float x, float y, float size, SKColor color, float maxWidth,
        SKTextAlign align = SKTextAlign.Left)
    {
        font.Size = size;
        Paint.Style = SKPaintStyle.Fill;
        Paint.Color = color;
        Canvas.DrawText(SkillCardRenderer.Ellipsis(value, font, maxWidth), x, y, align, font, Paint);
    }

    public void Rect(SKRect rect, SKColor color, float radius = 16)
    {
        Paint.Style = SKPaintStyle.Fill;
        Paint.Color = color;
        Canvas.DrawRoundRect(rect, radius, radius, Paint);
    }

    public void Line(SKPoint from, SKPoint to, SKColor color, float width = 1)
    {
        Paint.Style = SKPaintStyle.Stroke;
        Paint.StrokeWidth = width;
        Paint.Color = color;
        Canvas.DrawLine(from, to, Paint);
    }

    public void Path(IReadOnlyList<SKPoint> points, SKColor color, float width, bool closed, byte fillAlpha = 0)
    {
        using var builder = new SKPathBuilder();
        for (var i = 0; i < points.Count; i++)
        {
            if (i == 0) builder.MoveTo(points[i]); else builder.LineTo(points[i]);
        }
        if (closed) builder.Close();
        using var path = builder.Detach();
        if (fillAlpha > 0)
        {
            Paint.Style = SKPaintStyle.Fill;
            Paint.Color = color.WithAlpha(fillAlpha);
            Canvas.DrawPath(path, Paint);
        }
        Paint.Style = SKPaintStyle.Stroke;
        Paint.StrokeWidth = width;
        Paint.Color = color;
        Canvas.DrawPath(path, Paint);
    }

    public byte[] ToPng()
    {
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static string Label(string value) => Culture.TextInfo.ToTitleCase(value.Replace('_', ' '));

    public static string Number(double? value) => value?.ToString("N2", Culture) ?? "—";

    public void Dispose()
    {
        Paint.Dispose();
        font.Dispose();
        typeface.Dispose();
        surface.Dispose();
    }
}
