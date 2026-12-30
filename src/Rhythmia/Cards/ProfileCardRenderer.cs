using System.Globalization;
using System.Text.Json;
using Rhythmia.Api;
using Rhythmia.Commands;
using SkiaSharp;

namespace Rhythmia.Cards;

public sealed partial class SkillCardRenderer
{
    private const int MaximumProfileAxes = 24;
    private const int MaximumDominantAxes = 6;
    private const string Unavailable = "Indisponível";
    private static readonly SKColor Background = SKColor.Parse("#17111d");
    private static readonly SKColor Surface = SKColor.Parse("#2b192b");
    private static readonly SKColor Track = SKColor.Parse("#38283f");

    public byte[] RenderProfile(ProfileResponse profile, byte[]? avatar = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        // `ability` is left out: its scale does not match the skill ratings and its meaning is unconfirmed.
        var demonstrated = Scores(profile.Demonstrated);
        var confidence = Scores(profile.Confidence);
        var allAxes = demonstrated.Keys.Union(confidence.Keys)
            .OrderBy(RadarAxisOrder).ThenBy(axis => axis, StringComparer.Ordinal).ToArray();
        var axes = allAxes.Take(MaximumProfileAxes).ToArray();
        var colors = axes.Length == 0 ? [] : new SkillChartData(new SkillSummary
        {
            Ratings = axes.Select(axis => new SkillRating { Axis = axis, Family = AxisFamily(axis), Value = 0 }).ToList()
        }).Axes.ToDictionary(rating => rating.Axis, rating => SKColor.Parse(rating.Color), StringComparer.Ordinal);

        const int rowsY = 280;
        const int rowHeight = 56;
        using var card = new CardCanvas(Math.Max(920, rowsY + axes.Length * rowHeight + 40));
        card.Header(profile.Username, profile.GlobalRank, profile.Pp, avatar, "ANÁLISE DO SEU PERFIL");
        var date = profile.ComputedAt?.ToUniversalTime().ToString("dd/MM/yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture);
        card.Title("HABILIDADE POR EIXO", 48, 209);
        card.Text("Habilidade demonstrada · escala 0–100", 64, 240, 15, Muted, 500);
        card.Right("NOTA", 836, 240, 13, Muted, 110);
        card.Right("CONFIANÇA", 940, 240, 13, Muted, 110);
        if (axes.Length == 0)
            card.Text("Análise por eixo indisponível", 48, rowsY + 30, 21, Muted, 700);
        for (var i = 0; i < axes.Length; i++)
        {
            var axis = axes[i];
            var y = rowsY + i * rowHeight;
            var color = colors[axis];
            card.Text(FormatSkillLabel(axis), 48, y + 18, 18, Ink, 200);
            card.Bar(264, y + 3, 490, 18, Lookup(demonstrated, axis), color);
            card.Right(Score(Lookup(demonstrated, axis)), 836, y + 21, 26, color, 80, bold: true);
            card.Right(Share(Lookup(confidence, axis)) ?? "—", 940, y + 18, 15, Muted, 80);
        }
        if (allAxes.Length > axes.Length)
            card.Text($"+{allAxes.Length - axes.Length} eixos não exibidos", 48, card.Height - 24, 14, Muted, 500);

        card.Title("ESTILO DE JOGO", 1000, 209);
        card.Text(date is null ? "Data da análise indisponível" : $"Calculado em {date}", 1016, 240, 15, Muted, 416);
        (string Label, string Property)[] traits =
            [("Especialização", "specialization"), ("Versatilidade", "versatility"), ("Consistência", "consistency")];
        for (var i = 0; i < traits.Length; i++)
        {
            var x = 1064 + i * 152;
            var value = Fraction(Property(profile.Traits, traits[i].Property));
            card.Gauge(x, 334, 56, value);
            card.Center(Share(value) ?? "—", x, 344, 26, value is null ? Muted : Ink, 96, bold: true);
            card.Center(traits[i].Label, x, 428, 16, Muted, 140);
        }

        card.Title("EIXOS DOMINANTES", 1000, 506);
        var dominant = Strings(Property(profile.Traits, "dominant_axes"));
        if (dominant is null or { Length: 0 })
            card.Text(dominant is null ? Unavailable : "Nenhum em destaque", 1000, 550, 19, Muted, 430);
        else
            for (var i = 0; i < Math.Min(dominant.Length, MaximumDominantAxes); i++)
            {
                var x = 1000 + i % 2 * 220;
                var y = 528 + i / 2 * 54;
                var color = colors.TryGetValue(dominant[i], out var known) ? known : Pink;
                card.Rect(new SKRect(x, y, x + 212, y + 44), color.WithAlpha(45), 22);
                card.Rect(new SKRect(x + 16, y + 17, x + 26, y + 27), color, 5);
                card.Text(FormatSkillLabel(dominant[i]), x + 38, y + 28, 17, Ink, 162);
            }

        card.Title("EVIDÊNCIAS ANALISADAS", 1000, 746);
        var evidence = Count(Property(profile.Traits, "evidence_count"));
        card.Text(evidence is null ? Unavailable : DiscordText.Integer(evidence), 1000, 818,
            evidence is null ? 24 : 56, evidence is null ? Muted : Ink, 430, bold: evidence is not null);
        return card.ToPng();
    }

    public byte[] RenderOverview(PlayerOverview overview, byte[]? avatar = null, byte[]? newestCover = null)
    {
        ArgumentNullException.ThrowIfNull(overview);
        using var card = new CardCanvas(930);
        card.Header(overview.Username, overview.GlobalRank, overview.Pp, avatar, "SEU RESUMO DE JOGADOR");

        (string Label, string Value)[] account =
        [
            ("PAÍS", string.IsNullOrWhiteSpace(overview.CountryCode) ? Unavailable : overview.CountryCode),
            ("RANKING NO PAÍS", Rank(overview.CountryRank)),
            ("PRECISÃO", IsNonNegative(overview.Accuracy) ? $"{Number(overview.Accuracy)}%" : Unavailable),
            ("JOGADAS", overview.PlayCount is >= 0 ? DiscordText.Integer(overview.PlayCount) : Unavailable)
        ];
        for (var i = 0; i < account.Length; i++)
        {
            var center = 24 + 358 * i + 179;
            card.Center(account[i].Label, center, 196, 15, Muted, 320);
            card.Center(account[i].Value, center, 240, 36, Ink, 320, bold: true);
        }
        card.Rect(new SKRect(48, 274, 1432, 276), Track, 1);

        var summary = overview.Summary;
        card.Title("SUAS MELHORES JOGADAS", 48, 326);
        var analysed = Count(Property(summary, "count"));
        var mod = Text(Property(summary, "most_used_mod"));
        var share = Fraction(Property(summary, "most_used_mod_share"));
        var sr = NonNegative(Property(summary, "sr_median"));
        var bpm = NonNegative(Property(summary, "bpm_median"));
        var length = NonNegative(Property(summary, "length_median_s"));

        void Stat(int column, int row, string label, string value, string detail)
        {
            var x = 48 + column * 472;
            var y = 372 + row * 136;
            card.Text(label, x, y, 15, Muted, 430);
            card.Text(value, x, y + 50, value == Unavailable ? 23 : 44, value == Unavailable ? Muted : Ink, 430,
                bold: value != Unavailable);
            card.Text(detail, x, y + 80, 15, Muted, 430);
        }

        Stat(0, 0, "TOP PLAYS ANALISADAS", analysed is null ? Unavailable : DiscordText.Integer(analysed), "");
        Stat(1, 0, "MOD FAVORITO", mod ?? Unavailable,
            Share(share) is { } used ? $"em {used} das top plays" : "Frequência indisponível");
        card.Bar(520, 462, 300, 10, share, Pink);
        Stat(2, 0, "STAR RATING MEDIANO", sr is null ? Unavailable : Number(sr), "");
        Stat(0, 1, "BPM MEDIANO", bpm is null ? Unavailable : Number(Math.Round(bpm.Value)),
            Range("Faixa", summary, "bpm_min", "bpm_max"));
        Stat(1, 1, "DURAÇÃO MEDIANA", Duration(length), "");
        var ppMin = NonNegative(Property(summary, "pp_min"));
        var ppMax = NonNegative(Property(summary, "pp_max"));
        Stat(2, 1, "MAIOR PP", ppMax is null ? Unavailable : Number(Math.Round(ppMax.Value)),
            ppMin is null ? "Mínimo indisponível" : $"Menor da lista: {Number(Math.Round(ppMin.Value))}");

        card.Title("TOP PLAY MAIS RECENTE", 48, 668);
        NewestPlay(card, Property(summary, "newest"), newestCover);
        return card.ToPng();
    }

    private static void NewestPlay(CardCanvas card, JsonElement newest, byte[]? cover)
    {
        var bounds = new SKRect(48, 690, 1432, 900);
        card.Rect(bounds, Surface, 18);
        if (newest.ValueKind != JsonValueKind.Object)
        {
            card.Text(Unavailable, 76, 804, 23, Muted, 900);
            return;
        }

        card.Cover(bounds, cover);
        card.Text(Text(Property(newest, "title")) ?? "Mapa não informado", 76, 738, 30, Ink, 1150, bold: true);
        var artist = Text(Property(newest, "artist")) ?? "Artista não informado";
        var version = Text(Property(newest, "version")) ?? "Dificuldade não informada";
        card.Text($"{artist}  ·  {version}", 76, 772, 19, Muted, 1150);
        var mods = Strings(Property(newest, "mods"));
        card.Text(mods is null ? "Mods: —" : mods.Length == 0 ? "Mods: NM" : $"Mods: {string.Join(", ", mods.Take(12))}",
            76, 804, 17, Pink, 1150, bold: true);

        var accuracy = Fraction(Property(newest, "accuracy"));
        var sr = NonNegative(Property(newest, "sr"));
        var pp = NonNegative(Property(newest, "pp"));
        var bpm = NonNegative(Property(newest, "bpm"));
        var combo = Count(Property(newest, "max_combo"));
        var misses = Count(Property(newest, "misses"));
        (string Label, string Value)[] stats =
        [
            ("STAR RATING", sr is null ? "—" : Number(sr)),
            ("PRECISÃO", accuracy is null ? "—" : $"{Number(accuracy * 100)}%"),
            ("PP", pp is null ? "—" : Number(Math.Round(pp.Value))),
            ("COMBO", combo is null ? "—" : $"{DiscordText.Integer(combo)}x"),
            ("MISSES", misses is null ? "—" : DiscordText.Integer(misses)),
            ("BPM", bpm is null ? "—" : Number(Math.Round(bpm.Value))),
            ("DURAÇÃO", NonNegative(Property(newest, "length_s")) is { } length ? Duration(length) : "—")
        ];
        for (var i = 0; i < stats.Length; i++)
        {
            var x = 76 + i * 184;
            card.Text(stats[i].Label, x, 844, 13, Muted, 170);
            card.Text(stats[i].Value, x, 878, 24, Ink, 170, bold: true);
        }

        var grade = Text(Property(newest, "grade"));
        if (grade is not null)
            card.Right(grade, 1400, 778, 72, GradeColor(grade), 160, bold: true);
    }

    private static string AxisFamily(string axis) => RadarAxisOrder(axis) switch
    {
        <= 4 => "aim",
        <= 7 => "tapping",
        8 => "reading",
        9 => "tech",
        10 => "accuracy",
        _ => "other"
    };

    private static JsonElement Property(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) ? property : default;

    private static double? NonNegative(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) && number >= 0
            ? number : null;

    private static double? Fraction(JsonElement value) => NonNegative(value) is { } number && number <= 1 ? number : null;

    private static long? Count(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && number >= 0 ? number : null;

    private static string? Text(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString() : null;

    private static string[]? Strings(JsonElement value) => value.ValueKind == JsonValueKind.Array
        ? value.EnumerateArray().Select(Text).OfType<string>().ToArray() : null;

    /// <summary>Axes present in the object; an invalid value keeps its row and is shown as unavailable.</summary>
    private static Dictionary<string, double?> Scores(JsonElement value)
    {
        var scores = new Dictionary<string, double?>(StringComparer.Ordinal);
        if (value.ValueKind != JsonValueKind.Object) return scores;
        foreach (var property in value.EnumerateObject())
            if (!string.IsNullOrWhiteSpace(property.Name))
                scores[property.Name.Trim()] = Fraction(property.Value);
        return scores;
    }

    private static double? Lookup(Dictionary<string, double?> scores, string axis) =>
        scores.TryGetValue(axis, out var value) ? value : null;

    private static string Score(double? fraction) =>
        fraction is { } value ? (value * 100).ToString("0", Culture) : "—";

    private static string? Share(double? fraction) => fraction is null ? null : $"{Score(fraction)}%";

    private static string Range(string label, JsonElement summary, string minimum, string maximum)
    {
        var low = NonNegative(Property(summary, minimum));
        var high = NonNegative(Property(summary, maximum));
        return low <= high
            ? $"{label}: {Number(Math.Round(low!.Value))}–{Number(Math.Round(high!.Value))}"
            : $"{label} indisponível";
    }

    private static string Duration(double? seconds)
    {
        if (seconds is not <= 86400) return Unavailable;
        var total = (int)Math.Round(seconds.Value);
        return $"{total / 60}:{total % 60:00}";
    }

    private sealed class CardCanvas : IDisposable
    {
        private readonly SKSurface _surface;
        private readonly SKTypeface _typeface = SKTypeface.FromFamilyName("DejaVu Sans");
        private readonly SKTypeface _boldTypeface = BoldTypeface();
        private readonly SKFont _font;
        private readonly SKFont _bold;
        private readonly SKPaint _paint = new() { IsAntialias = true };

        public CardCanvas(int height)
        {
            Height = height;
            _surface = SKSurface.Create(new SKImageInfo(Width, height))
                ?? throw new InvalidOperationException("Não foi possível criar o cartão.");
            _font = new SKFont(_typeface, 22);
            _bold = new SKFont(_boldTypeface, 22);
            _surface.Canvas.Clear(Background);
        }

        public int Height { get; }

        public void Header(string? username, long? globalRank, double? pp, byte[]? avatar, string tagline) =>
            DrawHeader(_surface.Canvas, _paint, _font, _bold, username, globalRank, pp, avatar, tagline);

        public void Title(string title, float x, float y) =>
            DrawSectionTitle(_surface.Canvas, _paint, _bold, title, x, y);

        public void Rect(SKRect rect, SKColor color, float radius = 16)
        {
            _paint.Style = SKPaintStyle.Fill;
            _paint.Color = color;
            _surface.Canvas.DrawRoundRect(rect, radius, radius, _paint);
        }

        public void Bar(float x, float y, float width, float height, double? fraction, SKColor color)
        {
            Rect(new SKRect(x, y, x + width, y + height), Track, height / 2);
            if (fraction > 0)
                DrawGradientBar(_surface.Canvas, _paint,
                    new SKRect(x, y, x + (float)(width * fraction.Value), y + height), color);
        }

        public void Gauge(float x, float y, float radius, double? fraction)
        {
            _paint.Style = SKPaintStyle.Stroke;
            _paint.StrokeWidth = 11;
            _paint.StrokeCap = SKStrokeCap.Round;
            _paint.Color = Track;
            _surface.Canvas.DrawCircle(x, y, radius, _paint);
            if (fraction > 0)
            {
                _paint.Color = Pink;
                using var builder = new SKPathBuilder();
                builder.AddArc(new SKRect(x - radius, y - radius, x + radius, y + radius), -90,
                    (float)(Math.Min(fraction.Value, 0.9999) * 360));
                using var arc = builder.Detach();
                _surface.Canvas.DrawPath(arc, _paint);
            }
            _paint.StrokeCap = SKStrokeCap.Butt;
        }

        public void Cover(SKRect bounds, byte[]? bytes)
        {
            if (bytes is not null) DrawBeatmapCover(_surface.Canvas, _paint, bounds, bytes);
        }

        public void Text(string value, float x, float y, float size, SKColor color,
            float maxWidth = float.PositiveInfinity, bool bold = false) =>
            DrawText(_surface.Canvas, _paint, bold ? _bold : _font, value, x, y, size, color, maxWidth);

        public void Center(string value, float x, float y, float size, SKColor color, float maxWidth, bool bold = false) =>
            DrawText(_surface.Canvas, _paint, bold ? _bold : _font, value, x, y, size, color, maxWidth, SKTextAlign.Center);

        public void Right(string value, float x, float y, float size, SKColor color, float maxWidth, bool bold = false) =>
            DrawText(_surface.Canvas, _paint, bold ? _bold : _font, value, x, y, size, color, maxWidth, SKTextAlign.Right);

        public byte[] ToPng()
        {
            using var image = _surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        public void Dispose()
        {
            _paint.Dispose();
            _font.Dispose();
            _bold.Dispose();
            _typeface.Dispose();
            _boldTypeface.Dispose();
            _surface.Dispose();
        }
    }
}
