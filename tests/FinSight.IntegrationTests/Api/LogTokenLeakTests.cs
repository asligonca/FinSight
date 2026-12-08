using FinSight.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinSight.IntegrationTests.Api;

// Opus bulgusu 4: Microsoft.AspNetCore.Hosting.Diagnostics "Request starting ... ?token=X" satırını Information'da yazar;
// doğrulama token'ı log'a düşmemeli (log toplayıcılara/destek ekranlarına sızar).
public class LogTokenLeakTests
{
    private const string Secret = "SECRET-VERIFY-TOKEN-abc123";

    [Theory]
    [InlineData("/api/auth/verify-email?token=" + Secret)]
    [InlineData("/api/health?token=" + Secret)]
    public async Task RequestWithTokenInTheQuery_neverAppearsInAnyLogLine(string url)
    {
        var logs = new ListLoggerProvider();
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
            b.UseSetting("DB_PASSWORD", "unused");
            b.UseSetting("FINSIGHT_MIGRATE", "false");
            b.ConfigureServices(s => s.AddLogging(l => l.AddProvider(logs).SetMinimumLevel(LogLevel.Trace)));
        });

        using var _ = await factory.CreateClient().GetAsync(url);

        logs.Entries.Where(e => e.Message.Contains(Secret) || (e.Exception?.ToString().Contains(Secret) ?? false))
            .Should().BeEmpty("token içeren URL hiçbir kategoriden loglanmamalı");
        logs.Entries.Should().NotContain(e => e.Category == "Microsoft.AspNetCore.Hosting.Diagnostics" && e.Level < LogLevel.Warning);
    }
}
