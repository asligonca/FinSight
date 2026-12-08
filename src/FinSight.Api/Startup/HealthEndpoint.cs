namespace FinSight.Api.Startup;

public static class HealthEndpoint
{
    // Java HealthController: GET /api/health -> düz metin (Spring HEAD'i de otomatik karşılar)
    public static IEndpointRouteBuilder MapHealth(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods("/api/health", ["GET", "HEAD"], async (HttpContext context) =>
        {
            // Results.Text başlığı "text/plain; charset=utf-8" biçimine çevirir; Spring "text/plain;charset=UTF-8" yazar
            context.Response.ContentType = "text/plain;charset=UTF-8";
            await context.Response.WriteAsync("Finsight API is running");
        });
        return endpoints;
    }
}
