using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Housing.Contracts.V1;

internal static partial class WireValue
{
    internal static JsonElement Object(string json, ReadOnlySpan<string> allowed)
    {
        JsonElement root;
        try
        {
            root = JsonElement.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException)
        {
            throw new FormatException();
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException();
        }

        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
            {
                throw new FormatException();
            }
        }

        return root;
    }

    internal static JsonElement Required(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) ? value : throw new FormatException();

    internal static string Text(JsonElement value)
    {
        try
        {
            if (value.ValueKind == JsonValueKind.String && value.GetString() is string text
                && text.Any(character => !char.IsWhiteSpace(character) && character is not (>= '\u001c' and <= '\u001f')))
            {
                return text;
            }
        }
        catch (InvalidOperationException)
        {
            // invalid Unicode escape
        }

        throw new FormatException();
    }

    internal static int Integer(JsonElement value, int minimum, int maximum) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number >= minimum && number <= maximum
            ? number : throw new FormatException();

    internal static T Status<T>(JsonElement value) where T : struct, Enum
    {
        string text = Text(value);
        return Enum.TryParse(text, out T status) && Enum.GetName(status) == text ? status : throw new FormatException();
    }

    internal static DateOnly Day(JsonElement value) =>
        DateOnly.TryParseExact(Text(value), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day)
            ? day : throw new FormatException();

    [GeneratedRegex(@"\A-?[0-9]+(\.[0-9]+)?\z", RegexOptions.NonBacktracking)]
    private static partial Regex FixedPoint();

    internal static decimal Amount(JsonElement value)
    {
        string text = Text(value);
        const NumberStyles Style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (!FixedPoint().IsMatch(text) || !decimal.TryParse(text, Style, CultureInfo.InvariantCulture, out decimal amount))
        {
            throw new FormatException();
        }

        // Decimal parsing can round a coefficient to fit. Only trailing zeros may disappear.
        int point = text.IndexOf('.');
        if (point >= 0 && text.AsSpan(point + 1).TrimEnd('0').Length > amount.Scale)
        {
            throw new FormatException();
        }

        return amount;
    }
}
