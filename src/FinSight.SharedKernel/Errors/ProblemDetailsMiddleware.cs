using System.Text.Json;
using FinSight.SharedKernel.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using System.Globalization;

namespace FinSight.SharedKernel.Errors;

// GlobalExceptionHandler + Spring çerçeve hata işleyicisinin tek noktası:
//  1) kayıt defterindeki (modül/çerçeve) exception eşlemeleri -> ProblemDetail
//  2) okunamayan gövde (JsonException, BadHttpRequestException 400) -> 400 "Failed to read request"
//  3) 404 / 405 / 415 ve GÖVDESİZ yanıt -> aynı ProblemDetail gövdesi (Spring çerçeve hataları)
//  4) yakalanmayan hata -> Spring Boot /error JSON'u {timestamp,status,error,path}, ayrıntı sızmaz, hata loglanır
public sealed class ProblemDetailsMiddleware(
    RequestDelegate next,
    ExceptionProblemRegistry registry,
    TimeProvider timeProvider,
    ILogger<ProblemDetailsMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // İstemci bağlantıyı kesti: yanıtlanacak kimse yok, hata değil
            return;
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            await HandleExceptionAsync(context, exception);
            return;
        }

        // Spring DispatcherServlet: bilinen yola OPTIONS, 405 yerine 200 + Allow ile otomatik yanıtlanır
        if (!context.Response.HasStarted && context.Response.StatusCode == 405 && HttpMethods.IsOptions(context.Request.Method)
            && context.Response.ContentType is null && !string.IsNullOrEmpty(context.Response.Headers.Allow.ToString()))
        {
            FrameworkProblems.WriteOptionsResponse(context.Response);
            return;
        }

        if (!context.Response.HasStarted && IsEmptyFrameworkError(context.Response))
        {
            await ProblemDetailWriter.WriteAsync(context, BuildFrameworkProblem(context));
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        // Hata sonrası kısmen kurulmuş başlıklar (ör. Set-Cookie, Content-Type) yanıta sızmasın
        context.Response.Clear();

        if (registry.TryMap(exception, out var mapped))
        {
            await ProblemDetailWriter.WriteAsync(context, mapped);
            return;
        }

        if (exception is JsonException or BadHttpRequestException { StatusCode: 400 })
        {
            await ProblemDetailWriter.WriteAsync(context, FrameworkProblems.UnreadableBody());
            return;
        }

        // Kestrel MaxRequestBodySize aşımı. Java/Tomcat JSON gövdesine sınır koymaz; en yakın Spring karşılığı
        // MaxUploadSizeExceededException ProblemDetail'idir (413 "Content Too Large")
        if (exception is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge })
        {
            await ProblemDetailWriter.WriteAsync(context, new ProblemResponse(413, "Content Too Large", "Maximum upload size exceeded"));
            return;
        }

        if (exception is BadHttpRequestException bad)
        {
            await ProblemDetailWriter.WriteAsync(context, new ProblemResponse(bad.StatusCode, null, null));
            return;
        }

        logger.LogError(exception, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
        await WriteErrorBodyAsync(context);
    }

    private static bool IsEmptyFrameworkError(HttpResponse response)
        => response.StatusCode is 404 or 405 or 415
           && response.ContentType is null
           && (response.ContentLength is null or 0);

    private static ProblemResponse BuildFrameworkProblem(HttpContext context)
    {
        var request = context.Request;
        return context.Response.StatusCode switch
        {
            405 => FrameworkProblems.MethodNotAllowed(request.Method, context.Response.Headers.Allow.ToString()),
            415 => FrameworkProblems.UnsupportedMediaType(request.ContentType, request.Method),
            _ => FrameworkProblems.NotFound(request.Path.Value ?? string.Empty),
        };
    }

    // Spring Boot BasicErrorController (JSON): timestamp ISO-8601 (ölçüldü: 2026-12-08T04:05:35.342Z), mesaj/iz YOK (server.error.include-* varsayılanı)
    private async Task WriteErrorBodyAsync(HttpContext context)
    {
        var body = new
        {
            timestamp = timeProvider.GetUtcNow().UtcDateTime.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss.fff'Z'", CultureInfo.InvariantCulture),
            status = 500,
            error = ReasonPhrases.GetReasonPhrase(500),
            path = context.Request.PathBase.Add(context.Request.Path).ToUriComponent(),
        };
        context.Response.StatusCode = 500;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(body, FinSightJson.Default));
    }
}
