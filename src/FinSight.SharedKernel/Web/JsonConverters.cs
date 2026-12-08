using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinSight.SharedKernel.Web;

// Jackson varsayılanı ALLOW_COERCION_OF_SCALARS: string alana gelen sayı/true/false metne çevrilir ({"firstName":123} -> "123").
// Nesne/dizi ise reddedilir (Jackson MismatchedInputException -> 400 "Failed to read request").
public sealed class CoercingStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString();
            case JsonTokenType.Number:
                // Jackson getText(): sayının ORİJİNAL yazımı (1.0 -> "1.0")
                return Encoding.UTF8.GetString(reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan);
            case JsonTokenType.True:
                return "true";
            case JsonTokenType.False:
                return "false";
            default:
                throw new JsonException("Cannot coerce structured value to string");
        }
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

// LocalDate: yalnız yyyy-MM-dd (ISO_LOCAL_DATE). DateOnly için .NET'in yerleşiği de aynı biçimi yazar; okumada katı doğrulama burada.
public sealed class DateOnlyJsonConverter : JsonConverter<DateOnly>
{
    private const string Format = "yyyy-MM-dd";

    public override DateOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("Date must be an ISO-8601 string (yyyy-MM-dd)");
        }
        return DateOnly.TryParseExact(reader.GetString(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : throw new JsonException("Invalid ISO-8601 date");
    }

    public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options)
        => writer.WriteStringValue(value.ToString(Format, CultureInfo.InvariantCulture));
}

// Enum: ad olduğu gibi yazılır, okumada BÜYÜK/küçük harf duyarlı (Jackson varsayılanı); sayı reddedilir.
public sealed class StrictEnumConverterFactory : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        => (JsonConverter)Activator.CreateInstance(typeof(StrictEnumConverter<>).MakeGenericType(typeToConvert))!;

    private sealed class StrictEnumConverter<T> : JsonConverter<T>
        where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // Enum.TryParse sayı metnini ("1") ve virgüllü bileşimi de kabul eder; Jackson yalnız sabit adını kabul eder
            if (reader.TokenType == JsonTokenType.String
                && reader.GetString() is { } name
                && Enum.GetNames<T>().Contains(name, StringComparer.Ordinal))
            {
                return Enum.Parse<T>(name);
            }
            throw new JsonException("Invalid enum value");
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.ToString());
    }
}
