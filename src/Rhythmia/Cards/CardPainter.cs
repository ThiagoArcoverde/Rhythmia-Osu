using System.Globalization;
using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>Surface, palette and bounded text shared by every card.</summary>
internal sealed class CardPainter : IDisposable
{
    public const int Width = 1100;
    public const int Margin = 24;
    /// <summary>Bottom of the header without and with the strip of numbers.</summary>
    public const int CompactHero = 164;
    public const int FullHero = 306;
    public static readonly SKColor Cream = SKColor.Parse("#f3e7d3");
    public static readonly SKColor Pink = SKColor.Parse("#ff68a5");
    public static readonly SKColor Blue = SKColor.Parse("#8fafff");
    public static readonly SKColor Ink = SKColor.Parse("#f5edf3");
    public static readonly SKColor Muted = SKColor.Parse("#b8a4b3");
    public static readonly SKColor Panel = SKColor.Parse("#2b192b");
    public static readonly SKColor Grid = SKColor.Parse("#453449");
    public static readonly SKColor Light = SKColor.Parse("#ddcfd9");
    public static readonly SKColor Gold = SKColor.Parse("#ffd36e");
    public static readonly SKColor Background = SKColor.Parse("#17111d");
    public static readonly SKColor Track = SKColor.Parse("#38283f");
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    private readonly SKSurface surface;
    private readonly SKTypeface typeface = SKTypeface.FromFamilyName("DejaVu Sans");
    private readonly SKFont font;
    private readonly SKTypeface boldTypeface = CardTheme.BoldTypeface();
    private readonly SKFont boldFont;
    public SKPaint Paint { get; } = new() { IsAntialias = true };
    public SKCanvas Canvas => surface.Canvas;

    public CardPainter(int height)
    {
        surface = SKSurface.Create(new SKImageInfo(Width, height))
            ?? throw new InvalidOperationException("Não foi possível criar o cartão.");
        font = new SKFont(typeface, 22);
        boldFont = new SKFont(boldTypeface, 22);
        Canvas.Clear(Background);
    }

    public void Text(string value, float x, float y, float size, SKColor color, float maxWidth,
        SKTextAlign align = SKTextAlign.Left, bool bold = false)
    {
        var font = bold ? boldFont : this.font;
        value = string.Concat(value.Select(ch => char.IsControl(ch) ? ' ' : ch));
        font.Size = size;
        Paint.Style = SKPaintStyle.Fill;
        Paint.Color = color;
        Canvas.DrawText(CardTheme.Ellipsis(value, font, maxWidth), x, y, align, font, Paint);
    }

    /// <summary>Header of a one-player card: avatar, name and, when given, a strip of numbers.</summary>
    public void Hero(string? name, string subtitle, byte[]? avatar, params (string Label, string Value, SKColor Color)[] stats)
    {
        var full = stats.Length > 0;
        Header(new SKRect(Margin, Margin, Width - Margin, full ? FullHero : CompactHero), 800);
        var frame = full ? new SKRect(52, 50, 182, 180) : new SKRect(44, 42, 148, 146);
        Avatar(avatar, frame);
        Text(string.IsNullOrWhiteSpace(name) ? "Jogador desconhecido" : name, frame.Right + 30, frame.Top + (full ? 66 : 48),
            full ? 46 : 42, Ink, 600, bold: true);
        Text(subtitle, frame.Right + 30, frame.Top + (full ? 104 : 88), 21, Muted, 660);
        Text("RHYTHMIA", Width - 48, 86, 34, Pink, 240, SKTextAlign.Right, bold: true);
        if (!full) return;
        Rect(new SKRect(40, 202, Width - 40, 290), Background.WithAlpha(150), 16);
        var cell = (Width - 80f) / stats.Length;
        for (var i = 0; i < stats.Length; i++)
        {
            var center = 40 + cell * (i + 0.5f);
            Text(stats[i].Label, center, 230, 16, Muted, cell - 14, SKTextAlign.Center);
            Text(stats[i].Value, center, 270, 33, stats[i].Color, cell - 14, SKTextAlign.Center, bold: true);
        }
    }

    /// <summary>Standard content block.</summary>
    public void Box(SKRect bounds) => Rect(bounds, Panel, 18);

    /// <param name="gradient">Three colours from the top left to the bottom right corner.</param>
    public void Header(SKRect bounds, float circlesX, SKColor[]? gradient = null) =>
        CardTheme.DrawHeaderBackdrop(Canvas, Paint, bounds, circlesX, gradient);

    /// <summary>Player picture, the only element with the cream border.</summary>
    public void Avatar(byte[]? image, SKRect rect)
    {
        var outer = rect;
        outer.Inflate(4, 4);
        Rect(outer, Cream, 22);
        CardTheme.DrawAvatar(Canvas, Paint, image, rect);
    }

    /// <summary>Beatmap cover cropped to the frame; without one, a plain tile with a star.</summary>
    public void Cover(byte[]? image, SKRect frame, float radius)
    {
        Rect(frame, Track, radius);
        using var bitmap = CardTheme.DecodeAvatar(image);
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

    /// <summary>Wide cover darkened from the left so text stays readable; a plain panel without one.</summary>
    public void Banner(byte[]? image, SKRect frame, float radius)
    {
        using (var bitmap = CardTheme.DecodeAvatar(image))
        {
            if (bitmap is null)
            {
                Box(frame);
                return;
            }
        }
        Cover(image, frame, radius);
        using var shader = SKShader.CreateLinearGradient(new SKPoint(frame.Left, 0), new SKPoint(frame.Right, 0),
            [Background.WithAlpha(240), Background.WithAlpha(215), Background.WithAlpha(165)], [0f, 0.55f, 1f],
            SKShaderTileMode.Clamp);
        Paint.Style = SKPaintStyle.Fill;
        Paint.Color = SKColors.White;
        Paint.Shader = shader;
        Canvas.DrawRoundRect(frame, radius, radius, Paint);
        Paint.Shader = null;
    }

    public void Gauge(SKPoint center, float radius, double? fraction, SKColor color)
    {
        Paint.Style = SKPaintStyle.Stroke;
        Paint.StrokeWidth = 14;
        Paint.StrokeCap = SKStrokeCap.Round;
        Paint.Color = Track;
        Canvas.DrawCircle(center, radius, Paint);
        if (fraction > 0)
        {
            using var builder = new SKPathBuilder();
            builder.AddArc(new SKRect(center.X - radius, center.Y - radius, center.X + radius, center.Y + radius), -90,
                (float)(Math.Min(fraction.Value, 0.9999) * 360));
            using var arc = builder.Detach();
            Paint.Color = color;
            Canvas.DrawPath(arc, Paint);
        }
        Paint.StrokeCap = SKStrokeCap.Butt;
    }

    public void Star(SKPoint center, float radius, SKColor color) =>
        CardTheme.DrawStar(Canvas, Paint, center.X, center.Y, radius, color);

    public void Clock(SKPoint center, float radius, SKColor color)
    {
        Paint.Style = SKPaintStyle.Stroke;
        Paint.StrokeWidth = 2.5f;
        Paint.Color = color;
        Canvas.DrawCircle(center, radius, Paint);
        Canvas.DrawLine(center, new SKPoint(center.X, center.Y - radius * 0.6f), Paint);
        Canvas.DrawLine(center, new SKPoint(center.X + radius * 0.5f, center.Y), Paint);
    }

    public float TagWidth(string value, float height)
    {
        boldFont.Size = height * 0.55f;
        return Math.Min(boldFont.MeasureText(value), 240) + height;
    }

    /// <summary>Draws a filled label that starts at <paramref name="left"/> and returns its right edge.</summary>
    public float Tag(string value, float left, float top, float height, SKColor color)
    {
        var right = left + TagWidth(value, height);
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

    public void SectionTitle(string title, float x, float y)
    {
        Rect(new SKRect(x, y - 18, x + 5, y + 2), Pink, 2.5f);
        Text(title, x + 16, y, 20, Ink, 700, bold: true);
    }

    public void Bar(SKRect track, double value, SKColor color, bool fromRight = false)
    {
        Rect(track, Track, track.Height / 2);
        var length = (float)(track.Width * Math.Clamp(value / SkillChartData.Maximum, 0, 1));
        if (length <= 0) return;
        var filled = fromRight
            ? new SKRect(track.Right - length, track.Top, track.Right, track.Bottom)
            : new SKRect(track.Left, track.Top, track.Left + length, track.Bottom);
        CardTheme.DrawGradientBar(Canvas, Paint, filled, color, fromRight);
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

    /// <summary>Radar on the fixed 0–100 scale. With a single series each dot takes the colour of its axis.</summary>
    /// <returns>False when there are too many axes to label without overlaps.</returns>
    public bool Radar(SKPoint center, float radius, float labelSize, SKRect bounds,
        IReadOnlyList<(string Label, SKColor Color)> axes, params (IReadOnlyList<double> Values, SKColor Color)[] series)
    {
        double Angle(int i) => -Math.PI / 2 + 2 * Math.PI * i / axes.Count;
        SKPoint Point(int i, double value) => new(center.X + (float)(Math.Cos(Angle(i)) * radius * value / 100),
            center.Y + (float)(Math.Sin(Angle(i)) * radius * value / 100));
        SKPoint[] Ring(Func<int, double> value) => Enumerable.Range(0, axes.Count).Select(i => Point(i, value(i))).ToArray();
        for (var ring = 1; ring <= 5; ring++)
            Path(Ring(_ => ring * 20), Grid, 1, closed: true);
        for (var i = 0; i < axes.Count; i++)
            Line(center, Point(i, 100), Grid);
        foreach (var (values, color) in series)
            Path(Ring(i => values[i]), color, 3, closed: true, fillAlpha: 70);
        foreach (var (values, color) in series)
            for (var i = 0; i < axes.Count; i++)
            {
                Dot(Point(i, values[i]), 6, Ink);
                Dot(Point(i, values[i]), 4.5f, series.Length == 1 ? axes[i].Color : color);
            }
        if (axes.Count > 16) return false;
        for (var i = 0; i < axes.Count; i++)
        {
            var at = Point(i, 100 + 1400 / radius);
            var horizontal = Math.Cos(Angle(i));
            if (Math.Abs(horizontal) < 0.01)
                Text(axes[i].Label, at.X, at.Y + (Math.Sin(Angle(i)) < 0 ? 0 : labelSize - 4), labelSize, axes[i].Color, 260,
                    SKTextAlign.Center);
            else if (horizontal > 0)
                Text(axes[i].Label, at.X + 4, at.Y + 6, labelSize, axes[i].Color, bounds.Right - 10 - at.X - 4);
            else
                Text(axes[i].Label, at.X - 4, at.Y + 6, labelSize, axes[i].Color, at.X - 4 - bounds.Left - 10, SKTextAlign.Right);
        }
        return true;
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
