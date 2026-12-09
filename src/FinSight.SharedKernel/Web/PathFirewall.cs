using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace FinSight.SharedKernel.Web;

public static class PathFirewall
{
    public static IApplicationBuilder UseFinSightPathFirewall(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            var target = context.Features.Get<IHttpRequestFeature>()?.RawTarget ?? context.Request.Path.Value ?? string.Empty;
            var query = target.IndexOf('?', StringComparison.Ordinal);
            var path = query >= 0 ? target[..query] : target;

            if (IsSuspicious(path))
            {
                await WriteBadRequestAsync(context, path);
                return;
            }
            await next(context);
        });

    private static bool IsSuspicious(string path)
        => path.Contains('\\') || ContainsIgnoreCase(path, "%2f") || ContainsIgnoreCase(path, "%5c")
           || path.Contains(';') || ContainsIgnoreCase(path, "%3b") || ContainsIgnoreCase(path, "%2e") || path.Contains("%25", StringComparison.Ordinal)
           || path.Contains("//", StringComparison.Ordinal) || path.Contains("/./", StringComparison.Ordinal) || path.Contains("/../", StringComparison.Ordinal)
           || path.EndsWith("/.", StringComparison.Ordinal) || path.EndsWith("/..", StringComparison.Ordinal);

    private static bool ContainsIgnoreCase(string value, string part) => value.Contains(part, StringComparison.OrdinalIgnoreCase);

    private static async Task WriteBadRequestAsync(HttpContext context, string path)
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
