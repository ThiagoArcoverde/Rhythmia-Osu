using System.Globalization;
using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>Drawing and formatting shared by every card.</summary>
internal static class CardTheme
{
    private const int MaximumAvatarBytes = 8 * 1024 * 1024;
    private const int MaximumAvatarDimension = 2048;
    private static readonly SKColor Pink = CardPainter.Pink;
    private static readonly CultureInfo Culture = CardPainter.Culture;

    // Asking for bold by the resolved family name keeps the weight when "DejaVu Sans" falls back.
    internal static SKTypeface BoldTypeface()
    {
        using var regular = SKTypeface.FromFamilyName("DejaVu Sans");
        return SKTypeface.FromFamilyName(regular.FamilyName, SKFontStyle.Bold);
    }

    internal static void DrawGradientBar(SKCanvas canvas, SKPaint paint, SKRect rect, SKColor color, bool reversed = false)
    {
        using var shader = SKShader.CreateLinearGradient(new SKPoint(reversed ? rect.Right : rect.Left, rect.Top),
            new SKPoint(reversed ? rect.Left : rect.Right, rect.Top), [Blend(color, CardPainter.Background, 0.45f), color], SKShaderTileMode.Clamp);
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

    internal static void DrawHeaderBackdrop(SKCanvas canvas, SKPaint paint, SKRect bounds, float circlesX,
        SKColor[]? gradient = null)
    {
        canvas.Save();
        using (var clip = new SKRoundRect(bounds, 22, 22))
            canvas.ClipRoundRect(clip, SKClipOperation.Intersect, true);
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(bounds.Left, bounds.Top),
            new SKPoint(bounds.Right, bounds.Bottom), gradient ?? [CardPainter.Panel, SKColor.Parse("#321a34"), SKColor.Parse("#5a1f48")],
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

    internal static void DrawStar(SKCanvas canvas, SKPaint paint, float x, float y, float radius, SKColor? color = null)
    {
        using var builder = new SKPathBuilder();
        for (var i = 0; i < 10; i++)
        {
            var angle = -Math.PI / 2 + i * Math.PI / 5;
            var length = i % 2 == 0 ? radius : radius * 0.45f;
            var point = new SKPoint(x + (float)Math.Cos(angle) * length, y + (float)Math.Sin(angle) * length);
            if (i == 0) builder.MoveTo(point); else builder.LineTo(point);
        }
        builder.Close();
        using var star = builder.Detach();
        paint.Style = SKPaintStyle.Fill;
        paint.Color = color ?? Pink;
        canvas.DrawPath(star, paint);
    }

    internal static int RadarAxisOrder(string axis) => axis.Replace(' ', '_').ToLowerInvariant() switch
    {
        "snap_aim" => 0,
        "flow_aim" => 1,
        "wide_angle_aim" => 2,
        "precision" => 3,
        "aim_stamina" => 4,
        "speed" => 5,
        "speed_stamina" => 6,
        "finger_control" => 7,
        "density_reading" => 8,
        "slider_control" => 9,
        "accuracy" => 10,
        _ => 11
    };

    internal static void DrawAvatar(SKCanvas canvas, SKPaint paint, byte[]? bytes, SKRect rect)
    {
        canvas.Save();
        using var clipBuilder = new SKPathBuilder();
        clipBuilder.AddRoundRect(rect, 18, 18);
        using var clip = clipBuilder.Detach();
        canvas.ClipPath(clip, antialias: true);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = Pink;
        canvas.DrawRect(rect, paint);
        using var bitmap = DecodeAvatar(bytes);
        if (bitmap is not null)
        {
            var size = Math.Min(bitmap.Width, bitmap.Height);
            var left = (bitmap.Width - size) / 2f;
            var top = (bitmap.Height - size) / 2f;
            canvas.DrawBitmap(bitmap, new SKRect(left, top, left + size, top + size), rect,
                new SKSamplingOptions(SKFilterMode.Linear));
        }
        else
        {
            paint.Color = SKColor.Parse("#43203d");
            canvas.DrawCircle(rect.MidX, rect.Top + 31, 17, paint);
            canvas.DrawOval(new SKRect(rect.Left + 15, rect.Top + 54, rect.Right - 15, rect.Bottom + 20), paint);
        }
        canvas.Restore();
    }

    internal static SKColor GradeColor(string grade) => grade.ToUpperInvariant() switch
    {
        "FAIL" or "F" or "D" => SKColor.Parse("#ff6666"),
        "C" => SKColor.Parse("#c79cff"),
        "B" => SKColor.Parse("#8fafff"),
        "A" => SKColor.Parse("#7fe0a0"),
        "S" or "SH" or "X" or "XH" or "SS" => CardPainter.Gold,
        _ => CardPainter.Ink
    };

    internal static SKBitmap? DecodeAvatar(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0 || bytes.Length > MaximumAvatarBytes) return null;
        try
        {
            using var data = SKData.CreateCopy(bytes);
            using var codec = SKCodec.Create(data);
            if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0 ||
                codec.Info.Width > MaximumAvatarDimension || codec.Info.Height > MaximumAvatarDimension)
                return null;
            var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height,
                SKColorType.Rgba8888, SKAlphaType.Premul));
            if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == SKCodecResult.Success) return bitmap;
            bitmap.Dispose();
        }
        catch (ArgumentException) { }
        return null;
    }

    internal static string Ellipsis(string value, SKFont font, float width)
    {
        value = value.Replace('\r', ' ').Replace('\n', ' ');
        if (font.MeasureText(value) <= width) return value;
        var elements = StringInfo.ParseCombiningCharacters(value);
        var low = 0;
        var high = elements.Length;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            var end = mid == elements.Length ? value.Length : elements[mid];
            if (font.MeasureText(value[..end] + "…") <= width) low = mid;
            else high = mid - 1;
        }
        return value[..(low == elements.Length ? value.Length : elements[low])] + "…";
    }

    internal static string Number(double? value) => IsNonNegative(value) ? value!.Value.ToString("0.##", Culture) : "—";

    internal static string Whole(double? value) => value is >= 0 and < 1e15 ? value.Value.ToString("N0", Culture) : "—";

    internal static string Rank(long? value) => value is > 0 ? $"#{value.Value.ToString("N0", Culture)}" : "—";

    internal static string Percent(double? value) => !SkillChartData.IsScore(value) ? "—"
        : value < 0.01 ? $"<{Number(0.01)}%" : $"{Number(value)}%";

    internal static bool IsNonNegative(double? value) => value is >= 0 && double.IsFinite(value.Value);

    /// <summary>CL only marks scores set on the stable client; it does not change how the map plays.</summary>
    internal static string Mods(IEnumerable<string?>? mods)
    {
        if (mods is null) return "—";
        var shown = mods.Where(mod => !string.IsNullOrWhiteSpace(mod) && mod != "CL").Take(6).ToArray();
        return shown.Length == 0 ? "NM" : string.Concat(shown);
    }
}
