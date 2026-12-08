using FinSight.Api.Security;
using FinSight.Modules.Auth.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.UnitTests.Auth.Controllers;

// Java SecurityConfig izin listesi (PublicEndpoints) ile controller'ların gerçek yolları AYNI olmalı:
// listede olup controller'da karşılığı olmayan (ölü kayıt) ya da controller'da olup yanlışlıkla açık/kilitli kalan uç yok
public class AuthRoutesTests
{
    private static readonly string[] Expected =
    [
        "POST /api/auth/register", "POST /api/auth/login", "POST /api/auth/google", "POST /api/auth/google/restore", "GET /api/auth/providers",
        "POST /api/auth/refresh", "POST /api/auth/logout", "POST /api/auth/logout-all", "POST /api/auth/restore", "POST /api/auth/change-password",
        "POST /api/auth/change-email", "POST /api/auth/delete-account", "POST /api/auth/resend-verification",
        "GET /api/auth/verify-email", "POST /api/auth/verify-email",
        // Spring GET eşlemesine HEAD'i otomatik ekler (yanıtın gövdesini kesen sunucu); POST/diğerlerine eklenmez
        "HEAD /api/auth/providers", "HEAD /api/auth/verify-email",
    ];

    [Fact]
    public async Task AuthControllers_exposeExactlyTheJavaEndpoints_andPublicOnesMatchTheAllowlist()
    {
        await using var app = await new AuthWebHarness().StartAsync();
        var routes = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>()?.ControllerTypeInfo.Assembly == typeof(AuthController).Assembly)
            .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(m => $"{m} /{e.RoutePattern.RawText!.TrimStart('/')}"))
            .ToList();

        routes.Should().BeEquivalentTo(Expected);

        var publicRoutes = routes.Where(r =>
        {
            var parts = r.Split(' ');
            return PublicEndpoints.IsPublic(parts[0], parts[1]);
        });
        publicRoutes.Should().BeEquivalentTo(
        [
            "POST /api/auth/register", "POST /api/auth/login", "POST /api/auth/google", "POST /api/auth/google/restore", "POST /api/auth/refresh",
            "POST /api/auth/logout", "POST /api/auth/restore", "GET /api/auth/verify-email", "POST /api/auth/verify-email",
        ]);
        // listedeki her auth girdisinin karşılığı bir controller ucu
        PublicEndpoints.Entries.Where(e => e.Path.StartsWith("/api/auth"))
            .Select(e => $"{e.Method} {e.Path}").Should().OnlyContain(entry => routes.Contains(entry));
    }
}
