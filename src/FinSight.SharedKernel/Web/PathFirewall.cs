using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace FinSight.SharedKernel.Web;

// Spring Security StrictHttpFirewall + Tomcat'in yol reddi (çalışan Java uygulamasından ölçüldü). En dışta çalışır, güvenlik başlığı eklenmez:
//  - Tomcat: kodlanmış eğik çizgi (%2f), ters eğik çizgi (\ ve %5c) -> Tomcat'in HTML "HTTP Status 400 – Bad Request" sayfası
//  - Spring: ';' / %3b, %2e, %25, "//", "/./", "/../", sondaki "/." "/.." -> RequestRejectedException -> Boot /error JSON'u
//    {"timestamp","status":400,"error":"Bad Request","path":<ham yol>} (Content-Type application/json)
// ASP.NET'in yönlendirmesi bu yolları sessizce normalleştirip 200/401 verirdi; Java'da hepsi 400.
public static class PathFirewall
{
    private const string TomcatBadRequestPage =
        "<!doctype html><html lang=\"en\"><head><title>HTTP Status 400 – Bad Request</title><style type=\"text/css\">body {font-family:Tahoma,Arial,sans-serif;} "
        + "h1, h2, h3, b {color:white;background-color:#525D76;} h1 {font-size:22px;} h2 {font-size:16px;} h3 {font-size:14px;} p {font-size:12px;} "
        + "a {color:black;} .line {height:1px;background-color:#525D76;border:none;}</style></head><body><h1>HTTP Status 400 – Bad Request</h1></body></html>";

    public static IApplicationBuilder UseFinSightPathFirewall(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            var target = context.Features.Get<IHttpRequestFeature>()?.RawTarget ?? context.Request.Path.Value ?? string.Empty;
            var query = target.IndexOf('?', StringComparison.Ordinal);
            var path = query >= 0 ? target[..query] : target;

            if (IsRejectedByTomcat(path))
            {
                await WriteTomcatPageAsync(context);
                return;
            }
            if (IsRejectedBySpring(path))
            {
                await WriteSpringErrorAsync(context, path);
                return;
            }
            await next(context);
        });

    private static bool IsRejectedByTomcat(string path)
        => path.Contains('\\') || ContainsIgnoreCase(path, "%2f") || ContainsIgnoreCase(path, "%5c");

    private static bool IsRejectedBySpring(string path)
        => path.Contains(';') || ContainsIgnoreCase(path, "%3b") || ContainsIgnoreCase(path, "%2e") || path.Contains("%25", StringComparison.Ordinal)
           || path.Contains("//", StringComparison.Ordinal) || path.Contains("/./", StringComparison.Ordinal) || path.Contains("/../", StringComparison.Ordinal)
           || path.EndsWith("/.", StringComparison.Ordinal) || path.EndsWith("/..", StringComparison.Ordinal);

    private static bool ContainsIgnoreCase(string value, string part) => value.Contains(part, StringComparison.OrdinalIgnoreCase);

    private static async Task WriteTomcatPageAsync(HttpContext context)
    {
        var body = Encoding.UTF8.GetBytes(TomcatBadRequestPage);
        context.Response.StatusCode = 400;
        context.Response.ContentType = "text/html;charset=utf-8";
        context.Response.Headers.ContentLanguage = "en";
        context.Response.Headers.Connection = "close";
        context.Response.ContentLength = body.Length;
        await context.Response.Body.WriteAsync(body, context.RequestAborted);
    }

    private static async Task WriteSpringErrorAsync(HttpContext context, string path)
    {
        var timeProvider = context.RequestServices.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;
        var body = JsonSerializer.Serialize(new
        {
            timestamp = timeProvider.GetUtcNow().UtcDateTime.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss.fff'Z'", CultureInfo.InvariantCulture),
            status = 400,
            error = "Bad Request",
            path,
        }, FinSightJson.Default);
        context.Response.StatusCode = 400;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(body, context.RequestAborted);
    }
}
