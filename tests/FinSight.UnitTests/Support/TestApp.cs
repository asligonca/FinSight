using FinSight.SharedKernel;
using FinSight.SharedKernel.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinSight.UnitTests.Support;

// SharedKernel web davranışını (JSON, doğrulama, ProblemDetail, hata eşleme) DB'siz gerçek ASP.NET hattında sınar:
// TestServer + AddFinSightControllers + ProblemDetailsMiddleware. Test controller'ları yalnızca bu assembly'de.
public sealed class TestApp : IAsyncDisposable
{
    private readonly WebApplication _app;

    private TestApp(WebApplication app, HttpClient client)
    {
        _app = app;
        Client = client;
    }

    public HttpClient Client { get; }

    public IServiceProvider Services => _app.Services;

    public TestServer Server => _app.GetTestServer();

    public static async Task<TestApp> StartAsync(
        Action<IServiceCollection>? configureServices = null,
        Action<WebApplication>? configureApp = null,
        TimeProvider? timeProvider = null,
        Action<WebApplication>? configureEarly = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        if (timeProvider is not null)
        {
            builder.Services.AddSingleton(timeProvider);
        }
        builder.Services.AddFinSightControllers().AddApplicationPart(typeof(TestApp).Assembly);
        configureServices?.Invoke(builder.Services);

        var app = builder.Build();
        configureEarly?.Invoke(app);   // Program.cs ile aynı sıra: güvenlik duvarı ve başlıklar ProblemDetails'ten ÖNCE
        app.UseFinSightProblemDetails();
        configureApp?.Invoke(app);
        app.MapControllers();
        await app.StartAsync();
        return new TestApp(app, app.GetTestClient());
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}

// Yalnızca TestApp için: kayıt defteri eşlemesi olan örnek exception'lar
public sealed class SampleConflictException(string detail) : Exception(detail);

public static class TestAppExtensions
{
    public static IServiceCollection AddSampleMappings(this IServiceCollection services)
        => services.AddExceptionProblem<SampleConflictException>(_ =>
            new ProblemResponse(409, "Sample Conflict", "Sample already exists").WithProperty("code", "SAMPLE_CONFLICT"));
}
