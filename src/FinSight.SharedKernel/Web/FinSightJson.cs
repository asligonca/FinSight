using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinSight.SharedKernel.Web;

// Jackson (Spring Boot) varsayılanlarının System.Text.Json karşılığı. Tüm HTTP gövdeleri bu ayarlarla okunur/yazılır.
public static class FinSightJson
{
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        // Jackson ACCEPT_CASE_INSENSITIVE_PROPERTIES = false: "FirstName" bağlanmaz
        options.PropertyNameCaseInsensitive = false;
        // null alanlar yazılır (Jackson varsayılanı INCLUDE ALWAYS); bilinmeyen alan yok sayılır (FAIL_ON_UNKNOWN_PROPERTIES kapalı - Boot)
        options.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        options.UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip;
        // Jackson sayı alanına "12" metnini de kabul eder
        options.NumberHandling = JsonNumberHandling.AllowReadingFromString;
        // Jackson UTF-8'i olduğu gibi yazar; HTML kaçışı gerekmez (içerik JSON)
        options.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
        options.Converters.Add(new CoercingStringConverter());
        options.Converters.Add(new InstantJsonConverter());
        options.Converters.Add(new DateOnlyJsonConverter());
        options.Converters.Add(new StrictEnumConverterFactory());
    }

    public static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions();
        Configure(options);
        return options;
    }

    // Paylaşılan, değiştirilmeyen örnek (ProblemDetail yazıcı, testler)
    public static JsonSerializerOptions Default { get; } = CreateReadOnly();

    private static JsonSerializerOptions CreateReadOnly()
    {
        var options = CreateOptions();
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
