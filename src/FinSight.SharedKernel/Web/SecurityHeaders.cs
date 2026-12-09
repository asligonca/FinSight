using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace FinSight.SharedKernel.Web;

public static class SecurityHeaders
{
    public static IApplicationBuilder UseFinSightSecurityHeaders(this IApplicationBuilder app)
        => app.Use((context, next) =>
        {
            context.Response.OnStarting(static state =>
            {
                var http = (HttpContext)state;
                var headers = http.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers.XXSSProtection = "0";
                headers.XFrameOptions = "DENY";
                if (!headers.ContainsKey(HeaderNames.CacheControl) && !headers.ContainsKey(HeaderNames.Pragma) && !headers.ContainsKey(HeaderNames.Expires))
                {
                    headers.CacheControl = "no-cache, no-store, max-age=0, must-revalidate";
                    headers.Pragma = "no-cache";
                    headers.Expires = "0";
                }
                if (http.Request.IsHttps)
                {
                    headers.StrictTransportSecurity = "max-age=31536000 ; includeSubDomains";
                }
                return Task.CompletedTask;
            }, context);
            return next(context);
        });
}
