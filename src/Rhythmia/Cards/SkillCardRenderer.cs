using System.Globalization;
using System.Text.Json;
using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>Renders a self-contained PNG without network access or filesystem writes.</summary>
public sealed class SkillCardRenderer
{
    private const int Width = 1480;
    private const int MaximumAvatarBytes = 8 * 1024 * 1024;
    private const int MaximumAvatarDimension = 2048;
    private static readonly SKColor Pink = SKColor.Parse("#ff68a5");
    private static readonly SKColor Ink = SKColor.Parse("#f5edf3");
    private static readonly SKColor Muted = SKColor.Parse("#b8a4b3");
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    public byte[] Render(SkillSummary skills, PlayerOverview overview, byte[]? avatar = null)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(overview);
        var chart = new SkillChartData(skills);
        var families = chart.Axes.Select(r => r.Family).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        var labelSides = chart.Axes.Select((_, i) => Math.Cos(Angle(i, chart.Axes.Count)) >= 0)
            .GroupBy(right => right).Select(g => g.Count()).DefaultIfEmpty(0).Max();
        var panelHeight = Math.Max(650, Math.Max(labelSides * 30 + 110,
            575 + ((families.Length + 1) / 2) * 30));
        var height = panelHeight + 300;
        if (height > 16384)
            throw new ArgumentException("Há eixos demais para gerar um cartão legível.", nameof(skills));
        using var surface = SKSurface.Create(new SKImageInfo(Width, height))
            ?? throw new InvalidOperationException("Não foi possível criar o cartão.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColor.Parse("#17111d"));
        using var typeface = SKTypeface.FromFamilyName("DejaVu Sans");
        using var font = new SKFont(typeface, 22);
        using var paint = new SKPaint { IsAntialias = true };

        void Text(string value, float x, float y, float size = 22, SKColor? color = null, float maxWidth = float.PositiveInfinity)
        {
            font.Size = size;
            paint.Color = color ?? Ink;
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawText(Ellipsis(value, font, maxWidth), x, y, SKTextAlign.Left, font, paint);
        }
        void Rect(SKRect rect, SKColor color, float radius = 16)
        {
            paint.Style = SKPaintStyle.Fill;
            paint.Color = color;
            canvas.DrawRoundRect(rect, radius, radius, paint);
        }

        Rect(new SKRect(24, 24, Width - 24, 148), SKColor.Parse("#2b192b"));
        DrawAvatar(canvas, paint, avatar, new SKRect(42, 40, 134, 132));
        Text(string.IsNullOrWhiteSpace(overview.Username) ? "Jogador desconhecido" : overview.Username,
            158, 83, 34, maxWidth: 740);
        Text($"RANK GLOBAL  {Rank(overview.GlobalRank)}     PP  {Number(overview.Pp)}", 158, 119, 20, Muted, 900);
        Text("RHYTHMIA", 1110, 80, 34, Pink);
        Text("SUAS HABILIDADES EM FOCO", 1060, 115, 16, Muted);

        var bottom = 170 + panelHeight;
        Rect(new SKRect(24, 170, 802, bottom), SKColor.Parse("#211827"));
        Rect(new SKRect(820, 170, Width - 24, bottom), SKColor.Parse("#211827"));
        Text("RADAR DE HABILIDADES", 48, 209, 22, Pink);
        Text("Escala fixa · 0–100", 48, 238, 16, Muted);
        if (chart.HasRadar)
            DrawRadar(canvas, paint, chart, panelHeight, Text);
        else
            Text("Radar indisponível · exige pelo menos 3 eixos válidos", 68, 440, 21, Muted, 700);

        Text("GERAL", 846, 209, 22, Pink);
        Text(SkillChartData.IsScore(skills.Overall) ? Number(skills.Overall) : "Indisponível", 846, 257, 36);
        Text($"Percentual de topo: {Percent(skills.OverallTopPercent)}", 846, 295, 20, Muted, 580);
        Text($"População analisada pela API: {Population(skills.Population)}", 846, 328, 19, Muted, 580);
        Text($"Mais forte: {Strongest(skills.Strongest)}", 846, 361, 20, maxWidth: 580);
        Text("5 MELHORES HABILIDADES VÁLIDAS", 846, 412, 20, Pink);
        if (chart.TopRatings.Count == 0)
            Text("Avaliações indisponíveis", 846, 453, 20, Muted);
        for (var i = 0; i < chart.TopRatings.Count; i++)
        {
            var rating = chart.TopRatings[i];
            var y = 451 + i * 52;
            Text(rating.Axis, 846, y, 18, maxWidth: 360);
            Text($"{Number(rating.Value)} · topo {Percent(rating.TopPercent)}", 1214, y, 16, Muted, 215);
            Rect(new SKRect(846, y + 10, 1428, y + 20), SKColor.Parse("#38283f"), 5);
            if (rating.Value > 0)
                Rect(new SKRect(846, y + 10, 846 + (float)(582 * rating.Value / SkillChartData.Maximum), y + 20),
                    SKColor.Parse(rating.Color), 5);
        }
        Text("FAMÍLIAS", 846, 726, 16, Muted);
        for (var i = 0; i < families.Length; i++)
        {
            var x = 846 + i % 2 * 292;
            var y = 753 + i / 2 * 30;
            Rect(new SKRect(x, y - 12, x + 12, y), SKColor.Parse(chart.FamilyColors[families[i]]), 3);
            Text(families[i], x + 22, y, 16, maxWidth: 265);
        }

        var preferences = skills.Preferences;
        var footerY = bottom + 24;
        Rect(new SKRect(24, footerY, Width - 24, height - 24), SKColor.Parse("#2b192b"));
        var footer = new (string Label, string Value)[]
        {
            ("SR CONFORTÁVEL", NonNegative(preferences?.SrComfort, "★")),
            ("SR DE PICO", NonNegative(preferences?.SrPeak, "★")),
            ("FAIXA DE AR", ArRange(preferences)),
            ("DURAÇÃO", NonNegative(preferences?.LengthS, "s")),
            ("ESCOPO DOS DADOS", "Jogadores analisados pela API")
        };
        for (var i = 0; i < footer.Length; i++)
        {
            Text(footer[i].Label, 48 + i * 283, footerY + 30, 15, Pink);
            Text(footer[i].Value, 48 + i * 283, footerY + 59, i == 4 ? 16 : 19, maxWidth: 265);
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void DrawRadar(SKCanvas canvas, SKPaint paint, SkillChartData chart,
        int panelHeight, Action<string, float, float, float, SKColor?, float> text)
    {
        var center = new SKPoint(413, 170 + panelHeight / 2f + 20);
        const float radius = 180;
        SKPoint Point(int i, double value)
        {
            var angle = Angle(i, chart.Axes.Count);
            return new SKPoint(center.X + (float)(Math.Cos(angle) * radius * value / 100),
                center.Y + (float)(Math.Sin(angle) * radius * value / 100));
        }
        paint.StrokeWidth = 1;
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = SKColor.Parse("#514057");
        for (var ring = 1; ring <= 5; ring++)
        {
            using var builder = new SKPathBuilder();
            for (var i = 0; i < chart.Axes.Count; i++)
            {
                var p = Point(i, ring * 20);
                if (i == 0) builder.MoveTo(p); else builder.LineTo(p);
            }
            builder.Close();
            using var path = builder.Detach();
            canvas.DrawPath(path, paint);
        }
        for (var i = 0; i < chart.Axes.Count; i++)
            canvas.DrawLine(center, Point(i, 100), paint);
        using var polygonBuilder = new SKPathBuilder();
        for (var i = 0; i < chart.Axes.Count; i++)
        {
            var p = Point(i, chart.Axes[i].Value);
            if (i == 0) polygonBuilder.MoveTo(p); else polygonBuilder.LineTo(p);
        }
        polygonBuilder.Close();
        using var polygon = polygonBuilder.Detach();
        paint.Style = SKPaintStyle.Fill;
        paint.Color = Pink.WithAlpha(65);
        canvas.DrawPath(polygon, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = Pink;
        paint.StrokeWidth = 2;
        canvas.DrawPath(polygon, paint);
        for (var ring = 0; ring <= 5; ring++)
            text((ring * 20).ToString(CultureInfo.InvariantCulture), center.X + 5,
                center.Y - radius * ring / 5 + 17, 13, Muted, 40);

        // Two sorted label columns keep every axis readable even on dense radars.
        foreach (var right in new[] { false, true })
        {
            var indices = Enumerable.Range(0, chart.Axes.Count)
                .Where(i => (Math.Cos(Angle(i, chart.Axes.Count)) >= 0) == right)
                .OrderBy(i => Point(i, 100).Y).ToArray();
            for (var row = 0; row < indices.Length; row++)
            {
                var i = indices[row];
                var y = center.Y + (row - (indices.Length - 1) / 2f) * 30;
                var edge = Point(i, 100);
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = SKColor.Parse("#66516b");
                paint.StrokeWidth = 1;
                canvas.DrawLine(edge, new SKPoint(right ? 608 : 218, y - 6), paint);
                text(chart.Axes[i].Axis, right ? 616 : 42, y, 16,
                    SKColor.Parse(chart.Axes[i].Color), 164);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = SKColor.Parse(chart.Axes[i].Color);
                canvas.DrawCircle(Point(i, chart.Axes[i].Value), 3, paint);
            }
        }
    }

    private static double Angle(int index, int count) => -Math.PI / 2 + 2 * Math.PI * index / Math.Max(count, 1);

    private static void DrawAvatar(SKCanvas canvas, SKPaint paint, byte[]? bytes, SKRect rect)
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

    private static SKBitmap? DecodeAvatar(byte[]? bytes)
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

    private static string Ellipsis(string value, SKFont font, float width)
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

    private static string Number(double? value) => value is >= 0 && double.IsFinite(value.Value)
        ? value.Value.ToString("0.##", Culture) : "Indisponível";
    private static string Rank(long? value) => value is > 0 ? $"#{value.Value.ToString("N0", Culture)}" : "Indisponível";
    private static string Population(long? value) => value is > 0 ? value.Value.ToString("N0", Culture) : "Indisponível";
    private static string Percent(double? value) => SkillChartData.IsScore(value) ? $"{Number(value)}%" : "Indisponível";
    private static string NonNegative(double? value, string unit) => value is >= 0 && double.IsFinite(value.Value)
        ? $"{Number(value)} {unit}" : "Indisponível";
    private static string ArRange(SkillPreferences? p) =>
        p?.ArLow is >= 0 and <= 11 && p.ArHigh is >= 0 and <= 11 && p.ArLow <= p.ArHigh
            ? $"{Number(p.ArLow)}–{Number(p.ArHigh)}" : "Indisponível";
    private static string Strongest(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => "Indisponível",
        JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? "Indisponível" : value.GetString()!,
        _ => value.GetRawText()
    };
}
