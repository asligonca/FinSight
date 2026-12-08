using System.Net;
using System.Text;
using FinSight.SharedKernel;
using FinSight.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinSight.UnitTests.Web;

// Opus bulgusu 1: gerçek Kestrel'de 1 MB gövde sınırı aşılınca 413 ProblemDetail (TestServer sınırı uygulamaz)
public class RequestBodyLimitKestrelTests
{
    private static async Task<(WebApplication App, string Url)> StartKestrelAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = RequestLimits.MaxBodyBytes);
        builder.Services.AddFinSightControllers();
        var app = builder.Build();
        app.UseFinSightProblemDetails();
        app.MapPost("/echo", async (HttpContext ctx) =>
        {
            using var reader = new StreamReader(ctx.Request.Body);
            return (await reader.ReadToEndAsync()).Length;
        });
        await app.StartAsync();
        return (app, app.Urls.First());
    }

    [Fact]
    public async Task BodyAboveOneMegabyte_is413ProblemDetail()
    {
        var (app, url) = await StartKestrelAsync();
        await using var _ = app;
        using var client = new HttpClient { BaseAddress = new Uri(url) };

        var response = await client.PostAsync("/echo", new StringContent(new string('a', 1024 * 1024 + 1), Encoding.UTF8, "text/plain"));

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"status\":413");
    }

    [Fact]
    public async Task BodyUpToOneMegabyte_isAccepted()
    {
        var (app, url) = await StartKestrelAsync();
        await using var _ = app;
        using var client = new HttpClient { BaseAddress = new Uri(url) };

        var response = await client.PostAsync("/echo", new StringContent(new string('a', 1024 * 1024), Encoding.UTF8, "text/plain"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
