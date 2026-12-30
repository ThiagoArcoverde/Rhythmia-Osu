using System.Globalization;
using Rhythmia.Api;
using SkiaSharp;

namespace Rhythmia.Cards;

/// <summary>Renders a self-contained PNG without network access or filesystem writes.</summary>
public sealed partial class SkillCardRenderer
{
    private const int Width = 1480;
    private const int LeftContentX = 48;
    private const int LeftContentWidth = 730;
    private const int LeftContentCenter = LeftContentX + LeftContentWidth / 2;
    private const int MaximumAvatarBytes = 8 * 1024 * 1024;
    private const int MaximumAvatarDimension = 2048;
    private static readonly SKColor Pink = SKColor.Parse("#ff68a5");
    private static readonly SKColor Ink = SKColor.Parse("#f5edf3");
    private static readonly SKColor Muted = SKColor.Parse("#b8a4b3");
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    public byte[] Render(SkillSummary skills, PlayerOverview overview, byte[]? avatar = null,
        IReadOnlyList<RecentPlay>? recentPlays = null, IReadOnlyDictionary<long, byte[]>? beatmapCovers = null)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(overview);
        var chart = new SkillChartData(skills);
        var families = chart.Axes.Select(r => r.Family).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        var labelSides = chart.Axes.Select((_, i) => Math.Cos(Angle(i, chart.Axes.Count)) >= 0)
            .GroupBy(right => right).Select(g => g.Count()).DefaultIfEmpty(0).Max();
        var radarHeight = Math.Max(650, labelSides * 30 + 110);
        var legendY = 170 + radarHeight + 131;
        const int recentY = 760;
        var recentCount = Math.Min(recentPlays?.Count ?? 0, 3);
        var recentBottom = recentCount == 0 ? recentY + 50 : recentY + 216;
        var panelHeight = Math.Max(radarHeight + 169, recentBottom - 170);
        var height = panelHeight + 194;
        if (height > 16384)
            throw new ArgumentException("Há eixos demais para gerar um cartão legível.", nameof(skills));
        using var surface = SKSurface.Create(new SKImageInfo(Width, height))
            ?? throw new InvalidOperationException("Não foi possível criar o cartão.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColor.Parse("#17111d"));
        using var typeface = SKTypeface.FromFamilyName("DejaVu Sans");
        using var font = new SKFont(typeface, 22);
        using var boldTypeface = BoldTypeface();
        using var bold = new SKFont(boldTypeface, 22);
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
        void CenterText(string value, float x, float y, float size, SKColor? color, float maxWidth)
        {
            font.Size = size;
            paint.Color = color ?? Ink;
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawText(Ellipsis(value, font, maxWidth), x, y, SKTextAlign.Center, font, paint);
        }
        void RightText(string value, float x, float y, float size, SKColor? color, float maxWidth)
        {
            font.Size = size;
            paint.Color = color ?? Ink;
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawText(Ellipsis(value, font, maxWidth), x, y, SKTextAlign.Right, font, paint);
        }

        DrawHeader(canvas, paint, font, bold, overview.Username, overview.GlobalRank, overview.Pp, avatar,
            "SUAS HABILIDADES EM FOCO");

        DrawSectionTitle(canvas, paint, bold, "SKILL RADAR", 48, 209);
        Text("Escala fixa · 0–100", 64, 238, 15, Muted);
        if (chart.HasRadar)
            DrawRadar(canvas, paint, chart, radarHeight, Text, CenterText, RightText);
        else
            Text("Radar indisponível · exige pelo menos 3 eixos válidos", 68, 440, 21, Muted, 700);

        DrawSectionTitle(canvas, paint, bold, "OVERALL", 846, 209);
        var hasOverall = SkillChartData.IsScore(skills.Overall);
        var overall = hasOverall ? Number(skills.Overall) : "Indisponível";
        DrawText(canvas, paint, bold, overall, 846, 290, hasOverall ? 68 : 30, Ink);
        var badgeX = Math.Max(846 + bold.MeasureText(overall) + 24, 1040);
        var top = SkillChartData.IsScore(skills.OverallTopPercent)
            ? $"TOP {Percent(skills.OverallTopPercent)}" : "TOP INDISPONÍVEL";
        bold.Size = 18;
        var badgeWidth = bold.MeasureText(top) + 36;
        Rect(new SKRect(badgeX, 250, badgeX + badgeWidth, 290), Pink, 20);
        DrawText(canvas, paint, bold, top, badgeX + badgeWidth / 2, 277, 18, Background,
            badgeWidth - 36, SKTextAlign.Center);
        DrawSectionTitle(canvas, paint, bold, "SEUS PONTOS FORTES", 846, 362);
        if (chart.TopRatings.Count == 0)
            Text("Avaliações indisponíveis", 846, 405, 20, Muted);
        for (var i = 0; i < chart.TopRatings.Count; i++)
        {
            var rating = chart.TopRatings[i];
            var y = 405 + i * 62;
            var color = SKColor.Parse(rating.Color);
            DrawText(canvas, paint, bold, FormatSkillLabel(rating.Axis), 846, y, 19, Ink, 330);
            DrawText(canvas, paint, bold, Number(rating.Value), 1428, y, 24, color, 100, SKTextAlign.Right);
            RightText($"topo {Percent(rating.TopPercent)}", 1330, y, 15, Muted, 150);
            Rect(new SKRect(846, y + 12, 1428, y + 26), Track, 7);
            if (rating.Value > 0)
                DrawGradientBar(canvas, paint,
                    new SKRect(846, y + 12, 846 + (float)(582 * rating.Value / SkillChartData.Maximum), y + 26), color);
        }
        CenterText("SKILLSET", LeftContentCenter, legendY - 26, 16, Muted, LeftContentWidth);
        font.Size = 16;
        var familyWidth = (float)LeftContentWidth / Math.Max(families.Length, 1);
        var markerSize = Math.Min(12, familyWidth / 4);
        var familyLabels = families.Select(FormatSkillLabel).ToArray();
        var familyGap = Math.Min(24, familyWidth / 4);
        var familyWidths = familyLabels.Select(label => familyWidth >= 40
            ? Math.Min(font.MeasureText(label), familyWidth - markerSize - 8 - familyGap) + markerSize + 8
            : markerSize).ToArray();
        var legendWidth = familyWidths.Sum() + Math.Max(0, families.Length - 1) * familyGap;
        var familyX = LeftContentCenter - legendWidth / 2;
        for (var i = 0; i < families.Length; i++)
        {
            Rect(new SKRect(familyX, legendY - markerSize, familyX + markerSize, legendY),
                SKColor.Parse(chart.FamilyColors[families[i]]), 3);
            if (familyWidth >= 40)
                Text(familyLabels[i], familyX + markerSize + 8, legendY, 16,
                    maxWidth: familyWidths[i] - markerSize - 8);
            familyX += familyWidths[i] + familyGap;
        }

        DrawSectionTitle(canvas, paint, bold, "ÚLTIMAS JOGADAS · 24H", 846, recentY);
        if (recentPlays is null)
            Text("Partidas recentes indisponíveis", 846, recentY + 34, 18, Muted, 580);
        else if (recentPlays.Count == 0)
            Text("Nenhuma partida nas últimas 24 horas", 846, recentY + 34, 18, Muted, 580);
        else
        {
            foreach (var (play, i) in recentPlays.OrderByDescending(play => play.EndedAt).Take(3).Select((play, i) => (play, i)))
            {
                var x = 846 + i * 198;
                var y = recentY + 16;
                var bounds = new SKRect(x, y, x + 186, y + 200);
                Rect(bounds, SKColor.Parse("#2b192b"), 10);
                if (play.SetId is > 0 && beatmapCovers is not null && beatmapCovers.TryGetValue(play.SetId.Value, out var cover))
                    DrawBeatmapCover(canvas, paint, bounds, cover);
                var title = string.IsNullOrWhiteSpace(play.Title) ? "Mapa não informado" : play.Title;
                var version = string.IsNullOrWhiteSpace(play.Version) ? "Dificuldade não informada" : play.Version;
                var result = play.Passed == false ? "FAIL" : string.IsNullOrWhiteSpace(play.Grade)
                    ? play.Passed == true ? "PASS" : "—" : play.Grade;
                var accuracy = play.Accuracy is >= 0 and <= 1 && double.IsFinite(play.Accuracy.Value)
                    ? $"{Number(play.Accuracy.Value * 100)}%" : "Acc: —";
                var sr = IsNonNegative(play.Sr) ? $"SR {Number(play.Sr)}" : "SR: —";
                var pp = IsNonNegative(play.Pp) ? $"{Number(play.Pp)} PP" : "PP: —";
                var artist = string.IsNullOrWhiteSpace(play.Artist) ? "Artista não informado" : play.Artist;
                var combo = play.MaxCombo is >= 0 ? $"Combo: {play.MaxCombo.Value.ToString("N0", Culture)}x" : "Combo: —";
                var misses = play.Misses is >= 0 ? $"Misses: {play.Misses.Value.ToString("N0", Culture)}" : "Misses: —";
                var mods = play.Mods is null ? "Mods: —" : play.Mods.Count == 0 ? "Mods: NM" : $"Mods: {string.Join(", ", play.Mods)}";
                DrawText(canvas, paint, bold, title, x + 10, y + 23, 15, Ink, 166);
                Text(artist, x + 10, y + 43, 12, Muted, 166);
                Text(version, x + 10, y + 65, 12, Muted, 166);
                DrawText(canvas, paint, bold, result, x + 10, y + 92, 20, GradeColor(result), 65);
                RightText(sr, x + 176, y + 91, 13, Ink, 91);
                Text(accuracy, x + 10, y + 115, 14, Ink, 80);
                RightText(pp, x + 176, y + 115, 13, Ink, 80);
                Text(combo, x + 10, y + 140, 13, Ink, 166);
                Text(misses, x + 10, y + 162, 13, Ink, 166);
                Text(mods, x + 10, y + 185, 13, Muted, 166);
            }
        }

        var preferences = skills.Preferences;
        var metricsY = 170 + radarHeight - 48;
        var metrics = new (string Label, string Value, bool Star)[]
        {
            ("STAR RATING", Number(preferences?.SrComfort), IsNonNegative(preferences?.SrComfort)),
            ("PEAK STAR RATING", Number(preferences?.SrPeak), IsNonNegative(preferences?.SrPeak)),
            ("FAIXA DE AR", ArRange(preferences), false)
        };
        for (var i = 0; i < metrics.Length; i++)
        {
            var centerX = LeftContentX + (float)LeftContentWidth * (i + 0.5f) / metrics.Length;
            CenterText(metrics[i].Label, centerX, metricsY + 30, 16, Pink, 250);
            if (metrics[i].Star)
            {
                font.Size = 23;
                var valueWidth = font.MeasureText(metrics[i].Value);
                var left = centerX - (valueWidth + 28) / 2;
                DrawStar(canvas, paint, left + 10, metricsY + 60, 10);
                Text(metrics[i].Value, left + 28, metricsY + 67, 23, Ink, 220);
            }
            else
                CenterText(metrics[i].Value, centerX, metricsY + 67, 23, Ink, 220);
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void DrawRadar(SKCanvas canvas, SKPaint paint, SkillChartData chart,
        int panelHeight, Action<string, float, float, float, SKColor?, float> text,
        Action<string, float, float, float, SKColor?, float> centerText,
        Action<string, float, float, float, SKColor?, float> rightText)
    {
        var axes = chart.Axes.OrderBy(axis => RadarAxisOrder(axis.Axis)).ToArray();
        var center = new SKPoint(LeftContentCenter, 170 + panelHeight / 2f + 20);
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
            paint.Style = SKPaintStyle.Fill;
            paint.Color = Pink.WithAlpha(7);
            canvas.DrawPath(path, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = SKColor.Parse("#453449");
            canvas.DrawPath(path, paint);
        }
        for (var i = 0; i < chart.Axes.Count; i++)
            canvas.DrawLine(center, Point(i, 100), paint);
        using var polygonBuilder = new SKPathBuilder();
        for (var i = 0; i < axes.Length; i++)
        {
            var p = Point(i, axes[i].Value);
            if (i == 0) polygonBuilder.MoveTo(p); else polygonBuilder.LineTo(p);
        }
        polygonBuilder.Close();
        using var polygon = polygonBuilder.Detach();
        using (var shader = SKShader.CreateRadialGradient(center, radius,
            [Pink.WithAlpha(40), Pink.WithAlpha(130)], SKShaderTileMode.Clamp))
        {
            paint.Style = SKPaintStyle.Fill;
            paint.Color = SKColors.White;
            paint.Shader = shader;
            canvas.DrawPath(polygon, paint);
            paint.Shader = null;
        }
        paint.Style = SKPaintStyle.Stroke;
        paint.Color = Pink;
        paint.StrokeWidth = 3;
        canvas.DrawPath(polygon, paint);
        if (axes.Length <= 12)
        {
            for (var i = 0; i < axes.Length; i++)
            {
                var angle = Angle(i, axes.Length);
                var horizontal = Math.Cos(angle);
                var label = Point(i, 117);
                var color = SKColor.Parse(axes[i].Color);
                if (Math.Abs(horizontal) < 0.01)
                    centerText(FormatSkillLabel(axes[i].Axis), label.X,
                        label.Y + (Math.Sin(angle) < 0 ? -8 : 20), 16, color, 300);
                else if (horizontal > 0)
                    text(FormatSkillLabel(axes[i].Axis), label.X + 8, label.Y + 6, 16, color,
                        780 - label.X - 8);
                else
                    rightText(FormatSkillLabel(axes[i].Axis), label.X - 8, label.Y + 6, 16, color,
                        label.X - 50);
            }
        }
        else
        {
            foreach (var right in new[] { false, true })
            {
                var indices = Enumerable.Range(0, axes.Length)
                    .Where(i => (Math.Cos(Angle(i, axes.Length)) >= 0) == right)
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
                    text(FormatSkillLabel(axes[i].Axis), right ? 616 : 42, y, 16,
                        SKColor.Parse(axes[i].Color), 164);
                }
            }
        }
        for (var i = 0; i < axes.Length; i++)
        {
            paint.Style = SKPaintStyle.Fill;
            paint.Color = Ink;
            canvas.DrawCircle(Point(i, axes[i].Value), 7, paint);
            paint.Color = SKColor.Parse(axes[i].Color);
            canvas.DrawCircle(Point(i, axes[i].Value), 5, paint);
        }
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

    private static double Angle(int index, int count) => -Math.PI / 2 + 2 * Math.PI * index / Math.Max(count, 1);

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

    private static string FormatSkillLabel(string value) =>
        Culture.TextInfo.ToTitleCase(value.Replace('_', ' '));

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

    private static SKColor GradeColor(string grade) => grade.ToUpperInvariant() switch
    {
        "FAIL" or "F" or "D" => SKColor.Parse("#ff6666"),
        "C" => SKColor.Parse("#c79cff"),
        "B" => SKColor.Parse("#8fafff"),
        "A" => SKColor.Parse("#7fe0a0"),
        "S" or "SH" or "X" or "XH" or "SS" => Gold,
        _ => Ink
    };

    private static void DrawBeatmapCover(SKCanvas canvas, SKPaint paint, SKRect bounds, byte[] bytes)
    {
        using var bitmap = DecodeAvatar(bytes);
        if (bitmap is null)
        {
            Console.Error.WriteLine("Não foi possível decodificar a capa do beatmap.");
            return;
        }
        var scale = Math.Max(bounds.Width / bitmap.Width, bounds.Height / bitmap.Height);
        var width = bounds.Width / scale;
        var height = bounds.Height / scale;
        var source = new SKRect((bitmap.Width - width) / 2, (bitmap.Height - height) / 2,
            (bitmap.Width + width) / 2, (bitmap.Height + height) / 2);
        canvas.Save();
        using var clip = new SKRoundRect(bounds, 10, 10);
        canvas.ClipRoundRect(clip, SKClipOperation.Intersect, true);
        paint.Style = SKPaintStyle.Fill;
        paint.Color = SKColors.White;
        canvas.DrawBitmap(bitmap, source, bounds, new SKSamplingOptions(SKFilterMode.Linear), paint);
        paint.Color = new SKColor(23, 17, 29, 190);
        canvas.DrawRect(bounds, paint);
        canvas.Restore();
    }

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

    private static string Number(double? value) => value is >= 0 && double.IsFinite(value.Value)
        ? value.Value.ToString("0.##", Culture) : "Indisponível";
    private static string Rank(long? value) => value is > 0 ? $"#{value.Value.ToString("N0", Culture)}" : "Indisponível";
    internal static string Percent(double? value) => !SkillChartData.IsScore(value) ? "Indisponível"
        : value < 0.01 ? $"<{Number(0.01)}%" : $"{Number(value)}%";
    private static bool IsNonNegative(double? value) => value is >= 0 && double.IsFinite(value.Value);
    private static string ArRange(SkillPreferences? p) =>
        p?.ArLow is >= 0 and <= 11 && p.ArHigh is >= 0 and <= 11 && p.ArLow <= p.ArHigh
            ? $"{Number(p.ArLow)}–{Number(p.ArHigh)}" : "Indisponível";
}
