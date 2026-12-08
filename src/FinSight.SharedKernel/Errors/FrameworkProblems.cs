namespace FinSight.SharedKernel.Errors;

// Spring MVC çerçeve hataları (ResponseEntityExceptionHandler): gövde GlobalExceptionHandler'ın ProblemDetail'i ile aynı biçimde.
public static class FrameworkProblems
{
    // application/json, application/*+json: Spring Jackson dönüştürücüsünün desteklediği türler (415 yanıtının Accept başlığı)
    public const string SupportedMediaTypes = "application/json, application/*+json";

    // HttpMessageNotReadableException (bozuk JSON, eksik gövde, uyumsuz tip)
    public static ProblemResponse UnreadableBody() => new(400, null, "Failed to read request");

    // HttpRequestMethodNotSupportedException
    public static ProblemResponse MethodNotAllowed(string method, string? allow)
    {
        var problem = new ProblemResponse(405, null, $"Method '{method}' is not supported.");
        return string.IsNullOrEmpty(allow) ? problem : problem.WithHeader("Allow", allow);
    }

    // HttpMediaTypeNotSupportedException: Content-Type yoksa Spring application/octet-stream varsayar
    public static ProblemResponse UnsupportedMediaType(string? contentType)
        => new ProblemResponse(415, null, $"Content-Type '{(string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType)}' is not supported.")
            .WithHeader("Accept", SupportedMediaTypes);

    // NoResourceFoundException: eşleşen controller yok, Spring statik kaynak gibi arar
    public static ProblemResponse NotFound(string path)
        => new(404, null, $"No static resource {path.TrimStart('/')}.");
}
