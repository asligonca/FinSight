using FinSight.Modules.Auth.Jobs;
using FinSight.Modules.Auth.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FinSight.UnitTests.Scheduling;

// REFRESH_TOKEN_CLEANUP_CRON bağlantısı: zamanlama -> yeni kapsam -> RefreshTokenCleanupJob -> IRefreshTokenService
public class RefreshTokenCleanupBackgroundServiceTests
{
    private static (RefreshTokenCleanupBackgroundService Service, IRefreshTokenService Tokens, TrackedFakeTimeProvider Clock) Create(string cron)
    {
        var clock = new TrackedFakeTimeProvider(DateTimeOffset.Parse("2027-01-10T03:00:00Z"));
        var tokens = Substitute.For<IRefreshTokenService>();
        var services = new ServiceCollection();
        services.AddSingleton(tokens);
        services.AddLogging();
        services.AddScoped<RefreshTokenCleanupJob>();
        var provider = services.BuildServiceProvider();
        var service = new RefreshTokenCleanupBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new RefreshTokenOptions { CleanupCron = cron },
            clock,
            new CapturingLogger<RefreshTokenCleanupBackgroundService>());
        return (service, tokens, clock);
    }

    [Fact]
    public async Task EnabledCron_runsTheCleanupJob()
    {
        var (service, tokens, clock) = Create("0 30 3 * * *");
        var called = new TaskCompletionSource();
        tokens.PurgeExpiredAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            called.TrySetResult();
            return 1;
        });

        service.IsEnabled.Should().BeTrue();
        await service.StartAsync(CancellationToken.None);
        await clock.WaitForTimersAsync(1);
        clock.Advance(TimeSpan.FromMinutes(31));
        await called.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await service.StopAsync(CancellationToken.None);

        await tokens.Received(1).PurgeExpiredAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DashDisablesCleanup_neverCallsTheService()
    {
        var (service, tokens, clock) = Create("-");

        service.IsEnabled.Should().BeFalse();
        await service.StartAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromDays(2));
        await service.StopAsync(CancellationToken.None);

        tokens.ReceivedCalls().Should().BeEmpty();
    }
}
