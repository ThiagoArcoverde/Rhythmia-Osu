using System.Globalization;
using System.Text;
using System.Text.Json;
using Rhythmia.Api;

namespace Rhythmia.Commands;

public static class DiscordText
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");

    public static string Safe(string? value, int maxLength = 1024)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Não informado";
        var output = new StringBuilder();
        foreach (var ch in value)
        {
            if (char.IsControl(ch))
                continue;
            var text = ch switch
            {
                '@' => "＠",
                '`' or '*' or '_' or '~' or '|' or '\\' or '[' or ']' or '<' or '>' or '#' => "\\" + ch,
                _ => ch.ToString()
            };
            if (output.Length + text.Length > maxLength - 1)
            {
                output.Append('…');
                break;
            }
            output.Append(text);
        }
        return output.Length == 0 ? "Não informado" : output.ToString();
    }

    public static string Number(double? value, string suffix = "") =>
        value is { } number && double.IsFinite(number) ? number.ToString("N2", Portuguese) + suffix : "Não informado";

    public static string Integer(long? value) => value?.ToString("N0", Portuguese) ?? "Não informado";

    public static string Facts(JsonElement value) => Safe(PlainFacts(value), 850);

    public static string PlainFacts(JsonElement value)
    {
        var output = new StringBuilder();
        var remaining = 24;
        Append(value, output, 0, ref remaining);
        return string.IsNullOrWhiteSpace(output.ToString()) ? "Não informado" : output.ToString();
    }

    private static void Append(JsonElement value, StringBuilder output, int depth, ref int remaining)
    {
        if (remaining-- <= 0 || output.Length >= 800)
            return;
        if (depth >= 3 && value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
        {
            output.Append("…");
            return;
        }
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                output.Append('{');
                var firstProperty = true;
                foreach (var property in value.EnumerateObject())
                {
                    if (remaining <= 0 || output.Length >= 800) { output.Append("…"); break; }
                    if (!firstProperty) output.Append("; ");
                    firstProperty = false;
                    output.Append(Short(property.Name)).Append(": ");
                    Append(property.Value, output, depth + 1, ref remaining);
                }
                output.Append('}');
                break;
            case JsonValueKind.Array:
                output.Append('[');
                var firstItem = true;
                foreach (var item in value.EnumerateArray())
                {
                    if (remaining <= 0 || output.Length >= 800) { output.Append("…"); break; }
                    if (!firstItem) output.Append("; ");
                    firstItem = false;
                    Append(item, output, depth + 1, ref remaining);
                }
                output.Append(']');
                break;
            case JsonValueKind.String:
                output.Append(Short(value.GetString() ?? ""));
                break;
            case JsonValueKind.Number:
                output.Append(Short(value.GetRawText()));
                break;
            case JsonValueKind.True: output.Append("Sim"); break;
            case JsonValueKind.False: output.Append("Não"); break;
            default: output.Append("Não informado"); break;
        }
    }

    /// <summary>Tells the reader that the quota ran out and how old the data is; empty when everything is current.</summary>
    public static string StaleNotice(params ApiResult?[] results)
    {
        if (results.Max(result => result?.StaleFor) is not { } age) return "";
        var minutes = Math.Max(1, (int)age.TotalMinutes);
        var (count, unit) = minutes < 60 ? (minutes, "minuto") : (minutes / 60, "hora");
        return $"\n⚠️ Limite da API atingido: dados de {count} {unit}{(count == 1 ? "" : "s")} atrás.";
    }

    private static string Short(string value) => value.Length > 100 ? value[..99] + "…" : value;
}
