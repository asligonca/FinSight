namespace FinSight.Api.Startup;

public static class HealthEndpoint
{
    public static IEndpointRouteBuilder MapHealth(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods("/api/health", ["GET", "HEAD"], async (HttpContext context) =>
        {
            context.Response.ContentType = "text/plain;charset=UTF-8";
            await context.Response.WriteAsync("Finsight API is running");
        });
        return endpoints;
    }
}
