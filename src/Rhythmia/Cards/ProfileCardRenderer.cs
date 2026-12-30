using System.Globalization;
using Rhythmia.Api;
using Rhythmia.Commands;
using SkiaSharp;

namespace Rhythmia.Cards;

public sealed partial class SkillCardRenderer
{
    public byte[] RenderProfile(ProfileResponse profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var date = profile.ComputedAt?.ToUniversalTime().ToString("dd/MM/yyyy HH:mm 'UTC'", CultureInfo.InvariantCulture)
            ?? "Não informado";
        return RenderInformationCard(profile.Username, "ANÁLISE DO PERFIL", null,
            [
                ("RANKING GLOBAL", DiscordText.Integer(profile.GlobalRank)),
                ("PP", DiscordText.Number(profile.Pp)),
                ("DATA DA ANÁLISE", date)
            ],
            [
                ("HABILIDADE", DiscordText.PlainFacts(profile.Ability)),
                ("CONFIANÇA", DiscordText.PlainFacts(profile.Confidence)),
                ("HABILIDADE DEMONSTRADA", DiscordText.PlainFacts(profile.Demonstrated)),
                ("CARACTERÍSTICAS", DiscordText.PlainFacts(profile.Traits))
            ]);
    }

    public byte[] RenderOverview(PlayerOverview overview, byte[]? avatar = null)
    {
        ArgumentNullException.ThrowIfNull(overview);
        return RenderInformationCard(overview.Username, "RESUMO DO JOGADOR", avatar,
            [
                ("PAÍS", string.IsNullOrWhiteSpace(overview.CountryCode) ? "Não informado" : overview.CountryCode),
                ("RANKING GLOBAL", DiscordText.Integer(overview.GlobalRank)),
                ("RANKING NO PAÍS", DiscordText.Integer(overview.CountryRank)),
                ("PP", DiscordText.Number(overview.Pp)),
                ("PRECISÃO", DiscordText.Number(overview.Accuracy, "%")),
                ("JOGADAS", DiscordText.Integer(overview.PlayCount))
            ],
            [("RESUMO", DiscordText.PlainFacts(overview.Summary))]);
    }

    private static byte[] RenderInformationCard(string? username, string subtitle, byte[]? avatar,
        (string Label, string Value)[] statistics, (string Label, string Value)[] sections)
    {
        const int height = 900;
        using var surface = SKSurface.Create(new SKImageInfo(Width, height))
            ?? throw new InvalidOperationException("Não foi possível criar o cartão.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColor.Parse("#17111d"));
        using var typeface = SKTypeface.FromFamilyName("DejaVu Sans");
        using var font = new SKFont(typeface, 22);
        using var paint = new SKPaint { IsAntialias = true };

        void Rect(SKRect rect, SKColor color, float radius = 16)
        {
            paint.Style = SKPaintStyle.Fill;
            paint.Color = color;
            canvas.DrawRoundRect(rect, radius, radius, paint);
        }

        void Text(string value, float x, float y, float size, SKColor color, float maxWidth)
        {
            font.Size = size;
            paint.Style = SKPaintStyle.Fill;
            paint.Color = color;
            value = string.Concat(value.Select(ch => char.IsControl(ch) ? ' ' : ch));
            canvas.DrawText(Ellipsis(value, font, maxWidth), x, y, SKTextAlign.Left, font, paint);
        }

        void WrappedText(string value, float x, float y, float width, int maxLines)
        {
            value = string.Concat(value.Select(ch => char.IsControl(ch) ? ' ' : ch));
            font.Size = 21;
            var elements = StringInfo.ParseCombiningCharacters(value);
            var start = 0;
            for (var line = 0; line < maxLines && start < elements.Length; line++)
            {
                var offset = elements[start];
                if (line == maxLines - 1)
                {
                    Text(value[offset..], x, y + line * 31, 21, Ink, width);
                    return;
                }
                var low = start + 1;
                var high = elements.Length;
                var end = start;
                while (low <= high)
                {
                    var mid = (low + high) / 2;
                    var length = (mid == elements.Length ? value.Length : elements[mid]) - offset;
                    if (font.MeasureText(value.Substring(offset, length)) <= width)
                    {
                        end = mid;
                        low = mid + 1;
                    }
                    else high = mid - 1;
                }
                if (end == start) end++;
                var endOffset = end == elements.Length ? value.Length : elements[end];
                if (end < elements.Length)
                {
                    var whitespace = value.LastIndexOf(' ', endOffset - 1, endOffset - offset);
                    if (whitespace > offset) endOffset = whitespace;
                }
                Text(value[offset..endOffset].Trim(), x, y + line * 31, 21, Ink, width);
                while (start < elements.Length && elements[start] < endOffset) start++;
                while (start < elements.Length && char.IsWhiteSpace(value[elements[start]])) start++;
            }
        }

        Rect(new SKRect(24, 24, Width - 24, 148), SKColor.Parse("#2b192b"));
        DrawAvatar(canvas, paint, avatar, new SKRect(42, 40, 134, 132));
        Text(string.IsNullOrWhiteSpace(username) ? "Jogador desconhecido" : username, 158, 83, 34, Ink, 780);
        Text(subtitle, 158, 119, 18, Muted, 780);
        Text("RHYTHMIA", 1110, 80, 34, Pink, 300);
        Text("OSU!STANDARD", 1110, 115, 16, Muted, 300);

        var columns = statistics.Length == 3 ? 3 : 6;
        var statWidth = (Width - 48f) / columns;
        for (var i = 0; i < statistics.Length; i++)
        {
            var x = 24 + i * statWidth;
            Rect(new SKRect(x, 170, x + statWidth - 12, 280), SKColor.Parse("#211827"));
            Text(statistics[i].Label, x + 20, 207, 16, Pink, statWidth - 52);
            Text(statistics[i].Value, x + 20, 250, 23, Ink, statWidth - 52);
        }

        var sectionColumns = sections.Length == 1 ? 1 : 2;
        var sectionWidth = (Width - 48f) / sectionColumns;
        var sectionHeight = sections.Length == 1 ? 550 : 266;
        for (var i = 0; i < sections.Length; i++)
        {
            var x = 24 + i % sectionColumns * sectionWidth;
            var y = 300 + i / sectionColumns * (sectionHeight + 18);
            Rect(new SKRect(x, y, x + sectionWidth - 12, y + sectionHeight), SKColor.Parse("#211827"));
            Text(sections[i].Label, x + 24, y + 42, 21, Pink, sectionWidth - 60);
            WrappedText(sections[i].Value, x + 24, y + 82, sectionWidth - 60,
                sections.Length == 1 ? 14 : 6);
        }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
