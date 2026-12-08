using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace FinSight.SharedKernel.Web;

// Spring Security varsayılan yanıt başlıkları (HeaderWriterFilter): çalışan Java uygulamasında HER yanıtta görülür.
//  - X-Content-Type-Options: nosniff, X-Frame-Options: DENY, X-XSS-Protection: 0
//  - Cache-Control: no-cache, no-store, max-age=0, must-revalidate + Pragma: no-cache + Expires: 0
//    (yalnız yanıt bu üçünden birini kendisi koymadıysa; ör. doğrulama sayfası Cache-Control: no-store koyar ve Pragma/Expires gelmez)
// HSTS yalnız https isteğinde yazılır (Spring: includeSubDomains, 1 yıl); bu uygulama düz http dinler, yine de aynı kural uygulanır.
// Başlıklar yanıt kesinleştiği anda eklenir: controller/hata yazıcı ne koyduysa ona dokunulmaz.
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
