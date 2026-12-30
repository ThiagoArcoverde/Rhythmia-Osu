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
    public static readonly SKColor Grid = SKColor.Parse("#453449");
    public static readonly SKColor Gold = SKColor.Parse("#ffd36e");
    public static readonly SKColor Background = SKColor.Parse("#17111d");
    public static readonly SKColor Track = SKColor.Parse("#38283f");
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly SKSurface surface;
    private readonly SKTypeface typeface = SKTypeface.FromFamilyName("DejaVu Sans");
    private readonly SKFont font;
    private readonly SKTypeface boldTypeface = SkillCardRenderer.BoldTypeface();
    private readonly SKFont boldFont;
    public SKPaint Paint { get; } = new() { IsAntialias = true };
    public SKCanvas Canvas => surface.Canvas;

    public CardPainter(int width, int height)
    {
        surface = SKSurface.Create(new SKImageInfo(width, height))
            ?? throw new InvalidOperationException("Não foi possível criar o cartão.");
        font = new SKFont(typeface, 22);
        boldFont = new SKFont(boldTypeface, 22);
        Canvas.Clear(Background);
    }

    public void Text(string value, float x, float y, float size, SKColor color, float maxWidth,
        SKTextAlign align = SKTextAlign.Left, bool bold = false)
    {
        var font = bold ? boldFont : this.font;
        font.Size = size;
        Paint.Style = SKPaintStyle.Fill;
        Paint.Color = color;
        Canvas.DrawText(SkillCardRenderer.Ellipsis(value, font, maxWidth), x, y, align, font, Paint);
    }

    /// <param name="gradient">Three colours from the top left to the bottom right corner.</param>
    public void Header(SKRect bounds, float circlesX, SKColor[]? gradient = null) =>
        SkillCardRenderer.DrawHeaderBackdrop(Canvas, Paint, bounds, circlesX, gradient);

    public void Avatar(byte[]? image, SKRect rect, SKColor ring)
    {
        var outer = rect;
        outer.Inflate(4, 4);
        Rect(outer, ring, 22);
        SkillCardRenderer.DrawAvatar(Canvas, Paint, image, rect);
    }

    /// <summary>Beatmap cover cropped to the frame; without one, a plain tile with a star.</summary>
    public void Cover(byte[]? image, SKRect frame, float radius)
    {
        Rect(frame, Track, radius);
        using var bitmap = SkillCardRenderer.DecodeAvatar(image);
        if (bitmap is null)
        {
            Star(new SKPoint(frame.MidX, frame.MidY), frame.Height / 5, Grid);
            return;
        }
        var scale = Math.Max(frame.Width / bitmap.Width, frame.Height / bitmap.Height);
        var (width, height) = (frame.Width / scale, frame.Height / scale);
        var (left, top) = ((bitmap.Width - width) / 2, (bitmap.Height - height) / 2);
        Canvas.Save();
        using (var clip = new SKRoundRect(frame, radius, radius))
            Canvas.ClipRoundRect(clip, SKClipOperation.Intersect, true);
        Paint.Style = SKPaintStyle.Fill;
        Paint.Color = SKColors.White;
        Canvas.DrawBitmap(bitmap, new SKRect(left, top, left + width, top + height), frame,
            new SKSamplingOptions(SKFilterMode.Linear), Paint);
        Canvas.Restore();
    }

    public void Star(SKPoint center, float radius, SKColor color) =>
        SkillCardRenderer.DrawStar(Canvas, Paint, center.X, center.Y, radius, color);

    public void Clock(SKPoint center, float radius, SKColor color)
    {
        Paint.Style = SKPaintStyle.Stroke;
        Paint.StrokeWidth = 2.5f;
        Paint.Color = color;
        Canvas.DrawCircle(center, radius, Paint);
        Canvas.DrawLine(center, new SKPoint(center.X, center.Y - radius * 0.6f), Paint);
        Canvas.DrawLine(center, new SKPoint(center.X + radius * 0.5f, center.Y), Paint);
    }

    /// <summary>Draws a filled label that starts at <paramref name="left"/> and returns its right edge.</summary>
    public float Tag(string value, float left, float top, float height, SKColor color)
    {
        boldFont.Size = height * 0.55f;
        var right = left + Math.Min(boldFont.MeasureText(value), 240) + height;
        Rect(new SKRect(left, top, right, top + height), color.WithAlpha(50), height / 2);
        Text(value, (left + right) / 2, top + height * 0.69f, height * 0.55f, color, 240, SKTextAlign.Center, bold: true);
        return right;
    }

    /// <summary>Draws a filled label that ends at <paramref name="right"/>.</summary>
    public void Pill(string value, float right, float top, float height, SKColor color)
    {
        boldFont.Size = height * 0.6f;
        var width = boldFont.MeasureText(value) + height;
        Rect(new SKRect(right - width, top, right, top + height), color.WithAlpha(55), height / 2);
        Text(value, right - width / 2, top + height * 0.71f, height * 0.6f, color, width, SKTextAlign.Center, bold: true);
    }

    public void SectionTitle(string title, float x, float y) =>
        SkillCardRenderer.DrawSectionTitle(Canvas, Paint, boldFont, title, x, y);

    public void Bar(SKRect track, double value, SKColor color, bool fromRight = false)
    {
        Rect(track, Track, track.Height / 2);
        var length = (float)(track.Width * Math.Clamp(value / SkillChartData.Maximum, 0, 1));
        if (length <= 0) return;
        var filled = fromRight
            ? new SKRect(track.Right - length, track.Top, track.Right, track.Bottom)
            : new SKRect(track.Left, track.Top, track.Left + length, track.Bottom);
        SkillCardRenderer.DrawGradientBar(Canvas, Paint, filled, color, fromRight);
    }

    /// <summary>Fills the area between a line and the bottom of its plot, fading downwards.</summary>
    public void Area(IReadOnlyList<SKPoint> line, SKRect plot, SKColor color)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(line[0].X, plot.Bottom);
        foreach (var point in line) builder.LineTo(point);
        builder.LineTo(line[^1].X, plot.Bottom);
        builder.Close();
        using var path = builder.Detach();
        using var shader = SKShader.CreateLinearGradient(new SKPoint(0, plot.Top), new SKPoint(0, plot.Bottom),
            [color.WithAlpha(120), color.WithAlpha(8)], SKShaderTileMode.Clamp);
        Paint.Style = SKPaintStyle.Fill;
        Paint.Color = SKColors.White;
        Paint.Shader = shader;
        Canvas.DrawPath(path, Paint);
        Paint.Shader = null;
    }

    public void Dot(SKPoint center, float radius, SKColor color)
    {
        Paint.Style = SKPaintStyle.Fill;
        Paint.Color = color;
        Canvas.DrawCircle(center, radius, Paint);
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
        boldFont.Dispose();
        boldTypeface.Dispose();
        typeface.Dispose();
        surface.Dispose();
    }
}
