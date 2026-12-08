using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinSight.SharedKernel.Web;

// Java Instant ↔ DateTimeOffset. Yazım: DateTimeFormatter.ISO_INSTANT — kesir YOK ya da 3/6/9 hane (nano'nun en kısa 3'lü grubu), her zaman 'Z'.
// Örn. 2024-05-01T10:00:00Z, ...00.120Z, ...00.123456Z, ...00.123456700Z. (DateTimeOffset 100 ns çözünürlüklü: en fazla 7 anlamlı hane.)
public sealed class InstantJsonConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Instant must be an ISO-8601 string");
        }

        var text = reader.GetString()!;
        if (!TryParse(text, out var value))
        {
            throw new JsonException("Invalid ISO-8601 instant");
        }
        return value;
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
        => writer.WriteStringValue(Format(value));

    public static string Format(DateTimeOffset value)
    {
        var utc = value.UtcDateTime;
        var nanos = (utc.Ticks % TimeSpan.TicksPerSecond) * 100;
        var fraction = nanos switch
        {
            0 => "",
            _ when nanos % 1_000_000 == 0 => "." + (nanos / 1_000_000).ToString("D3", CultureInfo.InvariantCulture),
            _ when nanos % 1_000 == 0 => "." + (nanos / 1_000).ToString("D6", CultureInfo.InvariantCulture),
            _ => "." + nanos.ToString("D9", CultureInfo.InvariantCulture),
        };
        return utc.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss", CultureInfo.InvariantCulture) + fraction + "Z";
    }

    // ISO_INSTANT: tarih T saat, isteğe bağlı 9 haneye kadar kesir, Z (ya da ofset). .NET 7 haneye kadar kesir okur: fazlası kesilir.
    public static bool TryParse(string text, out DateTimeOffset value)
    {
        value = default;
        var trimmed = System.Text.RegularExpressions.Regex.Replace(
            text, @"(\.\d{7})\d{1,2}", "$1", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!System.Text.RegularExpressions.Regex.IsMatch(
                trimmed, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?(Z|[+-]\d{2}:\d{2})$", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
        {
            return false;
        }
        return DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out value);
    }
}
