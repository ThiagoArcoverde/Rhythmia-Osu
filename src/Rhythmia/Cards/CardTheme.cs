using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>Visual language shared by every card.</summary>
public sealed partial class SkillCardRenderer
{
    private static readonly SKColor Gold = SKColor.Parse("#ffd36e");

    // Asking for bold by the resolved family name keeps the weight when "DejaVu Sans" falls back.
    internal static SKTypeface BoldTypeface()
    {
        using var regular = SKTypeface.FromFamilyName("DejaVu Sans");
        return SKTypeface.FromFamilyName(regular.FamilyName, SKFontStyle.Bold);
    }

    private static void DrawText(SKCanvas canvas, SKPaint paint, SKFont font, string value, float x, float y,
        float size, SKColor color, float maxWidth = float.PositiveInfinity, SKTextAlign align = SKTextAlign.Left)
    {
        font.Size = size;
        paint.Style = SKPaintStyle.Fill;
        paint.Color = color;
        value = string.Concat(value.Select(ch => char.IsControl(ch) ? ' ' : ch));
        canvas.DrawText(Ellipsis(value, font, maxWidth), x, y, align, font, paint);
    }

    internal static void DrawGradientBar(SKCanvas canvas, SKPaint paint, SKRect rect, SKColor color, bool reversed = false)
    {
        using var shader = SKShader.CreateLinearGradient(new SKPoint(reversed ? rect.Right : rect.Left, rect.Top),
            new SKPoint(reversed ? rect.Left : rect.Right, rect.Top), [Blend(color, Background, 0.45f), color], SKShaderTileMode.Clamp);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = SKColors.White;
        paint.Shader = shader;
        canvas.DrawRoundRect(rect, rect.Height / 2, rect.Height / 2, paint);
        paint.Shader = null;
    }

    private static SKColor Blend(SKColor color, SKColor into, float amount) => new(
        (byte)(color.Red + (into.Red - color.Red) * amount),
        (byte)(color.Green + (into.Green - color.Green) * amount),
        (byte)(color.Blue + (into.Blue - color.Blue) * amount));

    private static void DrawHeader(SKCanvas canvas, SKPaint paint, SKFont regular, SKFont bold,
        string? username, long? globalRank, double? pp, byte[]? avatar, string tagline)
    {
        DrawHeaderBackdrop(canvas, paint, new SKRect(24, 24, Width - 24, 148), 1010);

        paint.Style = SKPaintStyle.Fill;
        paint.Color = Pink;
        canvas.DrawRoundRect(new SKRect(38, 36, 138, 136), 22, 22, paint);
        DrawAvatar(canvas, paint, avatar, new SKRect(42, 40, 134, 132));

        DrawText(canvas, paint, bold, string.IsNullOrWhiteSpace(username) ? "Jogador desconhecido" : username,
            162, 84, 40, Ink, 730);
        var x = 162f;
        foreach (var (label, value) in new[] { ("RANK GLOBAL", Rank(globalRank)), ("PP", Number(pp)) })
        {
            DrawText(canvas, paint, regular, label, x, 119, 15, Muted);
            x += regular.MeasureText(label) + 10;
            DrawText(canvas, paint, bold, value, x, 119, 22, Ink, 220);
            x += Math.Min(bold.MeasureText(value), 220) + 34;
        }

        DrawText(canvas, paint, bold, "RHYTHMIA", 1428, 84, 36, Pink, 300, SKTextAlign.Right);
        DrawText(canvas, paint, regular, tagline, 1428, 118, 15, Muted, 400, SKTextAlign.Right);
    }

    internal static void DrawHeaderBackdrop(SKCanvas canvas, SKPaint paint, SKRect bounds, float circlesX,
        SKColor[]? gradient = null)
    {
        canvas.Save();
        using (var clip = new SKRoundRect(bounds, 22, 22))
            canvas.ClipRoundRect(clip, SKClipOperation.Intersect, true);
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(bounds.Left, bounds.Top),
            new SKPoint(bounds.Right, bounds.Bottom), gradient ?? [Surface, SKColor.Parse("#321a34"), SKColor.Parse("#5a1f48")],
            [0f, 0.55f, 1f], SKShaderTileMode.Clamp))
        {
            paint.Style = SKPaintStyle.Fill;
            paint.Color = SKColors.White;
            paint.Shader = shader;
            canvas.DrawRect(bounds, paint);
            paint.Shader = null;
        }

        // Approach circles, the game's most recognisable shape.
        paint.Style = SKPaintStyle.Stroke;
        for (var ring = 0; ring < 4; ring++)
        {
            paint.StrokeWidth = ring == 0 ? 10 : 2;
            paint.Color = Pink.WithAlpha((byte)(60 - ring * 12));
            canvas.DrawCircle(circlesX, bounds.MidY, 34 + ring * 30, paint);
        }
        canvas.Restore();
    }

    internal static void DrawSectionTitle(SKCanvas canvas, SKPaint paint, SKFont bold, string title, float x, float y)
    {
        paint.Style = SKPaintStyle.Fill;
        paint.Color = Pink;
        canvas.DrawRoundRect(new SKRect(x, y - 18, x + 5, y + 2), 2.5f, 2.5f, paint);
        DrawText(canvas, paint, bold, title, x + 16, y, 20, Ink);
    }
}
