namespace FinSight.Api.Startup;

public static class HealthEndpoint
{
    // Java HealthController: GET /api/health -> düz metin (Spring HEAD'i de otomatik karşılar)
    public static IEndpointRouteBuilder MapHealth(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods("/api/health", ["GET", "HEAD"], () => Results.Text("Finsight API is running", "text/plain;charset=UTF-8"));
        return endpoints;
    }
}
