namespace FinSight.SharedKernel.Errors;

// Spring MVC çerçeve hataları (ResponseEntityExceptionHandler): gövde GlobalExceptionHandler'ın ProblemDetail'i ile aynı biçimde.
public static class FrameworkProblems
{
    // application/json, application/*+json: Spring Jackson dönüştürücüsünün desteklediği türler (415 yanıtının Accept başlığı)
    public const string SupportedMediaTypes = "application/json, application/*+json";

    // HttpMessageNotReadableException (bozuk JSON, eksik gövde, uyumsuz tip)
    public static ProblemResponse UnreadableBody() => new(400, null, "Failed to read request");

    // HttpRequestMethodNotSupportedException. Allow: Spring HEAD'i (GET ile otomatik gelen) listelemez ve yöntemleri bir
    // HashSet'ten yazar; sıra Java HashMap sırasıdır (ölçüldü: "PATCH, GET", "GET, POST")
    public static ProblemResponse MethodNotAllowed(string method, string? allow)
    {
        var problem = new ProblemResponse(405, null, $"Method '{method}' is not supported.");
        var methods = (allow ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(m => !m.Equals("HEAD", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        // Sıra Java HashMap sırasıdır ("GET, PATCH", "POST, GET"); Java çalıştırmalar arasında sırayı değiştirebiliyor, bu ölçülen yaygın sıradır
        return methods.Count == 0 ? problem : problem.WithHeader("Allow", string.Join(", ", Text.JavaHashMapOrder.Order(methods)));
    }

    // Spring HttpOptionsHandler: 200, boş gövde, Allow = desteklenen yöntemler (HashMap sırası; GET varsa hemen ardından HEAD; OPTIONS en sonda),
    // virgülle (boşluksuz) birleşik; ek olarak boş Accept-Patch ve Accept-Query başlıkları (Spring 7, ölçüldü)
    public static void WriteOptionsResponse(Microsoft.AspNetCore.Http.HttpResponse response)
    {
        var methods = response.Headers.Allow.ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(m => !m.Equals("HEAD", StringComparison.OrdinalIgnoreCase) && !m.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var ordered = new List<string>();
        foreach (var method in Text.JavaHashMapOrder.Order(methods))
        {
            ordered.Add(method);
            if (method == "GET")
            {
                ordered.Add("HEAD");
            }
        }
        ordered.Add("OPTIONS");

        response.StatusCode = 200;
        response.Headers.Allow = string.Join(",", ordered);
        response.Headers["Accept-Patch"] = string.Empty;
        response.Headers["Accept-Query"] = string.Empty;
        response.ContentLength = 0;
    }

    // HttpMediaTypeNotSupportedException. Spring Boot'un CharacterEncodingFilter'ı istek kodlamasını UTF-8 yaptığı için Tomcat
    // Content-Type'a ";charset=UTF-8" ekler (charset verilmediyse); ayrıştırılamayan değer "Could not parse Content-Type."
    // Content-Type hiç yoksa Spring application/octet-stream varsayar (charset eklenmez).
    // appendCharset=false: Spring'in `consumes` koşulu (form uç noktası) ham başlığı gösterir, Tomcat'in eklediği charset'i değil.
    // missingContentType: başlık yokken mesajdaki metin (genel yolda octet-stream varsayılır; form `consumes` koşulu 'null' yazar).
    // Accept: ucun desteklediği türler (varsayılan Jackson; form uç noktasında application/x-www-form-urlencoded); PATCH'te Accept-Patch de yazılır.
    public static ProblemResponse UnsupportedMediaType(
        string? contentType, string method = "POST", string supported = SupportedMediaTypes, bool appendCharset = true,
        string missingContentType = "application/octet-stream")
    {
        string detail;
        if (string.IsNullOrWhiteSpace(contentType))
        {
            detail = $"Content-Type '{missingContentType}' is not supported.";
        }
        else if (TryNormalizeContentType(contentType, appendCharset, out var normalized))
        {
            detail = $"Content-Type '{normalized}' is not supported.";
        }
        else
        {
            detail = "Could not parse Content-Type.";
        }

        var problem = new ProblemResponse(415, null, detail).WithHeader("Accept", supported);
        return string.Equals(method, "PATCH", StringComparison.OrdinalIgnoreCase) ? problem.WithHeader("Accept-Patch", supported) : problem;
    }

    // Spring MediaType.toString(): küçük harfli tür/alt tür, parametreler ";ad=değer" (boşluksuz); charset yoksa Tomcat ekler
    public static bool TryNormalizeContentType(string contentType, bool appendCharset, out string normalized)
    {
        normalized = string.Empty;
        if (!Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var parsed) || parsed.MediaType.Value is not { Length: > 0 } mediaType)
        {
            return false;
        }
        // Bilinmeyen charset de Spring'de ayrıştırma hatasıdır (Charset.forName başarısız)
        if (parsed.Charset.HasValue && !Web.JsonRequestCharset.TryGetEncoding(parsed.Charset.Value, out _))
        {
            return false;
        }

        var builder = new System.Text.StringBuilder(mediaType.ToLowerInvariant());
        var hasCharset = false;
        foreach (var parameter in parsed.Parameters)
        {
            hasCharset |= parameter.Name.Equals("charset", StringComparison.OrdinalIgnoreCase);
            builder.Append(';').Append(parameter.Name.Value).Append('=').Append(parameter.Value.Value);
        }
        if (!hasCharset && appendCharset)
        {
            builder.Append(";charset=UTF-8");
        }
        normalized = builder.ToString();
        return true;
    }

    // NoResourceFoundException: eşleşen controller yok, Spring statik kaynak gibi arar
    public static ProblemResponse NotFound(string path)
        => new(404, null, $"No static resource {path.TrimStart('/')}.");
}
