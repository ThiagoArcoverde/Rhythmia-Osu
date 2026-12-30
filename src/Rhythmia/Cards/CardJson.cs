using System.Text.Json;

namespace Rhythmia.Cards;

/// <summary>Reads loosely typed API fields; anything unexpected becomes null so cards show it as missing.</summary>
internal static class CardJson
{
    public static JsonElement Property(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) ? property : default;

    public static double? NonNegative(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) && number >= 0
            ? number : null;

    public static double? Fraction(JsonElement value) => NonNegative(value) is { } number && number <= 1 ? number : null;

    public static long? Count(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && number >= 0 ? number : null;

    public static string? JsonText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString() : null;

    public static string[]? Strings(JsonElement value) => value.ValueKind == JsonValueKind.Array
        ? value.EnumerateArray().Select(JsonText).OfType<string>().ToArray() : null;

    /// <summary>Axes present in the object; an invalid value keeps its row and is shown as unavailable.</summary>
    public static Dictionary<string, double?> Scores(JsonElement value)
    {
        var scores = new Dictionary<string, double?>(StringComparer.Ordinal);
        if (value.ValueKind != JsonValueKind.Object) return scores;
        foreach (var property in value.EnumerateObject())
            if (!string.IsNullOrWhiteSpace(property.Name))
                scores[property.Name.Trim()] = Fraction(property.Value);
        return scores;
    }

    public static string Score(double? fraction) =>
        fraction is { } value ? (value * 100).ToString("0", CardPainter.Culture) : "—";

    public static string Share(double? fraction) => fraction is null ? "—" : $"{Score(fraction)}%";
}
