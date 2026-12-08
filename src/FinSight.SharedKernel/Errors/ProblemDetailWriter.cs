using System.Collections;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using FinSight.SharedKernel.Web;

namespace FinSight.SharedKernel.Errors;

// Spring 7 / Jackson 3 ProblemDetail JSON biçimi. AddProblemDetails/traceId KULLANILMAZ: gövde Java ile birebir olmalı.
// Jackson @JsonInclude(NON_EMPTY): null, boş metin, boş koleksiyon/harita YAZILMAZ.
public static class ProblemDetailWriter
{
    public const string ContentType = "application/problem+json";

    public static async Task WriteAsync(HttpContext context, ProblemResponse problem, CancellationToken cancellationToken = default)
    {
        var response = context.Response;
        response.StatusCode = problem.Status;
        response.ContentType = ContentType;
        foreach (var (name, value) in problem.Headers)
        {
            // Tekrarlı ad varsa (örn. iki Allow) birleştirmek yerine sonuncusu; başlıklar küçük küme
            response.Headers[name] = value;
        }

        await using var stream = new MemoryStream();
        Serialize(stream, problem);
        response.ContentLength = stream.Length;
        stream.Position = 0;
        await stream.CopyToAsync(response.Body, cancellationToken);
    }

    public static string ToJson(ProblemResponse problem)
    {
        using var stream = new MemoryStream();
        Serialize(stream, problem);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Serialize(Stream stream, ProblemResponse problem)
    {
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = FinSightJson.Default.Encoder });
        writer.WriteStartObject();
        // Java'nın GERÇEK çıktısı (çalışan uygulamadan ölçüldü): Jackson 3 özellikleri alfabetik yazar (detail, instance, status, title, type),
        // "about:blank" türü ve Spring'in doldurmadığı instance YAZILMAZ; ek alanlar (errors, code...) sonda gelir.
        WriteIfNotEmpty(writer, "detail", problem.Detail);
        WriteIfNotEmpty(writer, "instance", problem.Instance);
        writer.WriteNumber("status", problem.Status);
        WriteIfNotEmpty(writer, "title", problem.Title ?? ReasonPhrases.GetReasonPhrase(problem.Status));
        if (problem.Type != "about:blank")
        {
            WriteIfNotEmpty(writer, "type", problem.Type);
        }
        foreach (var (name, value) in problem.Extensions)
        {
            if (IsEmpty(value))
            {
                continue;
            }
            writer.WritePropertyName(name);
            JsonSerializer.Serialize(writer, value, value!.GetType(), FinSightJson.Default);
        }
        writer.WriteEndObject();
    }

    private static void WriteIfNotEmpty(Utf8JsonWriter writer, string name, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            writer.WriteString(name, value);
        }
    }

    private static bool IsEmpty(object? value) => value switch
    {
        null => true,
        string s => s.Length == 0,
        IDictionary d => d.Count == 0,
        ICollection c => c.Count == 0,
        _ => false,
    };
}
