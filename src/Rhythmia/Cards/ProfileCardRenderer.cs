using Rhythmia.Api;
using SkiaSharp;
using static Rhythmia.Cards.CardJson;
using static Rhythmia.Cards.CardTheme;

namespace Rhythmia.Cards;

/// <summary>Demonstrated skill per axis, grouped by family, with the playing style traits.</summary>
public static class ProfileCardRenderer
{
    public const int MaximumAxes = 24;
    private const int Width = CardPainter.Width;
    private const int ColumnWidth = 519;
    private const int RowHeight = 66;
    private const int PanelPadding = 72;
    private const int Gap = 14;
    private const int SkillsTop = 590;

    public static byte[] Render(ProfileResponse profile, byte[]? avatar = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        // `ability` is left out: its scale does not match the skill ratings and its meaning is unconfirmed.
        var demonstrated = Scores(profile.Demonstrated);
        var confidence = Scores(profile.Confidence);
        var allAxes = demonstrated.Keys.Union(confidence.Keys)
            .OrderBy(RadarAxisOrder).ThenBy(axis => axis, StringComparer.Ordinal).ToArray();
        var axes = allAxes.Take(MaximumAxes).ToArray();
        string[] Group(int first, int last) => axes.Where(axis => RadarAxisOrder(axis) >= first && RadarAxisOrder(axis) <= last).ToArray();
        var aim = Group(0, 4);
        var tapping = Group(5, 7);
        var mixed = Group(8, 10);
        var others = Group(11, int.MaxValue);
        var dominant = Strings(Property(profile.Traits, "dominant_axes"));

        const int highlightsHeight = 138;
        var left = PanelHeight(aim.Length) + highlightsHeight;
        var right = PanelHeight(tapping.Length) + Math.Max(0, PanelHeight(mixed.Length) - Gap);
        var columns = Math.Max(left, right);
        var othersHeight = others.Length == 0 ? 0 : Gap + PanelPadding + (others.Length + 1) / 2 * RowHeight;
        var hidden = allAxes.Length - axes.Length;
        using var card = new CardPainter(SkillsTop + columns + othersHeight + (hidden > 0 ? 54 : 24));

        card.Hero(profile.Username, "Análise do seu perfil", avatar,
            ("RANK GLOBAL", Rank(profile.GlobalRank), CardPainter.Pink),
            ("PP", Whole(profile.Pp), CardPainter.Ink),
            ("EVIDÊNCIAS", Whole(Count(Property(profile.Traits, "evidence_count"))), CardPainter.Ink),
            ("ANALISADO EM", profile.ComputedAt?.UtcDateTime.ToString("dd/MM/yyyy", CardPainter.Culture) ?? "—", CardPainter.Ink));
        Traits(card, profile);

        card.SectionTitle("SUAS HABILIDADES", 40, SkillsTop - 22);
        card.Text("nota de 0 a 100 · confiança em %", Width - 40, SkillsTop - 23, 19, CardPainter.Muted, 600, SKTextAlign.Right);
        float y = SkillsTop;
        if (aim.Length > 0) Panel(24, y, ColumnWidth, "MIRA", aim, PanelHeight(aim.Length) - Gap);
        y += PanelHeight(aim.Length);
        Highlights(card, dominant, new SKRect(24, y, 24 + ColumnWidth, SkillsTop + columns));

        y = SkillsTop;
        if (tapping.Length > 0) Panel(557, y, ColumnWidth, "TAPPING", tapping, PanelHeight(tapping.Length) - Gap);
        y += PanelHeight(tapping.Length);
        if (mixed.Length > 0) Panel(557, y, ColumnWidth, "LEITURA, TÉCNICA E PRECISÃO", mixed, PanelHeight(mixed.Length) - Gap);
        if (axes.Length == 0)
        {
            card.Box(new SKRect(557, SkillsTop, Width - 24, SkillsTop + columns));
            card.Text("Habilidades indisponíveis", 816, SkillsTop + columns / 2f + 8, 22, CardPainter.Muted, 470, SKTextAlign.Center);
        }
        if (others.Length > 0)
            Panel(24, SkillsTop + columns + Gap, Width - 48, "OUTRAS", others, othersHeight - Gap, 2);
        if (hidden > 0)
            card.Text($"+{hidden} habilidades não exibidas", Width / 2f, SkillsTop + columns + othersHeight + 34, 18,
                CardPainter.Muted, 900, SKTextAlign.Center);
        return card.ToPng();

        void Panel(float x, float top, float width, string title, string[] group, float height, int perRow = 1)
        {
            card.Box(new SKRect(x, top, x + width, top + height));
            card.Text(title, x + 24, top + 38, 18, CardPainter.Muted, width - 48, bold: true);
            var cell = width / perRow;
            for (var i = 0; i < group.Length; i++)
            {
                var rowX = x + 24 + i % perRow * cell;
                var rowRight = x + (i % perRow + 1) * cell - 24;
                var baseline = top + 80 + i / perRow * RowHeight;
                var color = SkillChartData.AxisColor(group[i]);
                var score = demonstrated.GetValueOrDefault(group[i]);
                card.Text(CardPainter.Label(group[i]), rowX, baseline, 23, CardPainter.Ink, cell - 220);
                card.Text(Share(confidence.GetValueOrDefault(group[i])), rowRight - 62, baseline, 18, CardPainter.Muted, 80, SKTextAlign.Right);
                card.Text(Score(score), rowRight, baseline + 2, 32, color, 60, SKTextAlign.Right, bold: true);
                card.Bar(new SKRect(rowX, baseline + 14, rowRight, baseline + 26), (score ?? 0) * 100, color);
            }
        }
    }

    /// <summary>Height a family takes in its column, gap included; an empty one takes none.</summary>
    private static int PanelHeight(int rows) => rows == 0 ? 0 : PanelPadding + rows * RowHeight + Gap;

    private static void Traits(CardPainter card, ProfileResponse profile)
    {
        card.SectionTitle("ESTILO DE JOGO", 40, 354);
        (string Label, string Property, SKColor Color)[] traits =
        [
            ("Especialização", "specialization", CardPainter.Gold),
            ("Versatilidade", "versatility", CardPainter.Blue),
            ("Consistência", "consistency", CardPainter.Pink)
        ];
        for (var i = 0; i < traits.Length; i++)
        {
            var x = 24 + i * 355f;
            var value = Fraction(Property(profile.Traits, traits[i].Property));
            card.Box(new SKRect(x, 376, x + 342, 526));
            card.Gauge(new SKPoint(x + 80, 451), 46, value, traits[i].Color);
            card.Text(Share(value), x + 154, 456, 44, CardPainter.Ink, 170, bold: true);
            card.Text(traits[i].Label, x + 154, 488, 21, CardPainter.Muted, 176);
        }
    }

    private static void Highlights(CardPainter card, string[]? dominant, SKRect bounds)
    {
        card.Box(bounds);
        card.Star(new SKPoint(bounds.Left + 34, bounds.Top + 32), 11, CardPainter.Gold);
        card.Text("DESTAQUES", bounds.Left + 54, bounds.Top + 38, 18, CardPainter.Muted, 300, bold: true);
        if (dominant is null or { Length: 0 })
        {
            card.Text(dominant is null ? "Indisponível" : "Nenhum em destaque", bounds.Left + 24, bounds.Top + 92, 22,
                CardPainter.Muted, 460);
            return;
        }
        var (x, y) = (bounds.Left + 24, bounds.Top + 56);
        foreach (var axis in dominant)
        {
            const int height = 38;
            var label = CardPainter.Label(axis);
            if (x > bounds.Left + 24 && x + card.TagWidth(label, height) > bounds.Right - 20)
                (x, y) = (bounds.Left + 24, y + height + 8);
            if (y + height > bounds.Bottom) break;
            x = card.Tag(label, x, y, height, SkillChartData.AxisColor(axis)) + 8;
        }
    }
}
