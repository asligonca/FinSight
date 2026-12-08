using FinSight.Modules.User.Jobs;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FinSight.UnitTests.Scheduling;

// ACCOUNT_PURGE_CRON bağlantısı: zamanlama -> yeni kapsam -> AccountPurgeJob -> IUserService
public class AccountPurgeBackgroundServiceTests
{
    private static (AccountPurgeBackgroundService Service, IUserService Users, TrackedFakeTimeProvider Clock) Create(string cron)
    {
        var clock = new TrackedFakeTimeProvider(DateTimeOffset.Parse("2027-01-10T02:00:00Z"));
        var users = Substitute.For<IUserService>();
        var services = new ServiceCollection();
        services.AddSingleton(users);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton(new AccountDeletionPolicy(TimeSpan.FromDays(30)));
        services.AddLogging();
        services.AddScoped<AccountPurgeJob>();
        var provider = services.BuildServiceProvider();
        var service = new AccountPurgeBackgroundService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new AccountOptions { PurgeCron = cron },
            clock,
            new CapturingLogger<AccountPurgeBackgroundService>());
        return (service, users, clock);
    }

    [Fact]
    public async Task EnabledCron_runsThePurgeJobWithTheCutoffFromThePolicy()
    {
        var (service, users, clock) = Create("0 0 3 * * *");
        var called = new TaskCompletionSource<DateTimeOffset>();
        users.PurgeDeletedBeforeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                called.TrySetResult(call.Arg<DateTimeOffset>());
                return 1;
            });

        service.IsEnabled.Should().BeTrue();
        await service.StartAsync(CancellationToken.None);
        await clock.WaitForTimersAsync(1);
        clock.Advance(TimeSpan.FromHours(1));
        var cutoff = await called.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await service.StopAsync(CancellationToken.None);

        cutoff.Should().Be(DateTimeOffset.Parse("2026-12-11T03:00:00Z"));   // 2027-01-10 03:00 - 30 gün
    }

    [Fact]
    public async Task DashDisablesPurge_neverCallsTheUserService()
    {
        var (service, users, clock) = Create("-");

        service.IsEnabled.Should().BeFalse();
        await service.StartAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromDays(2));
        await service.StopAsync(CancellationToken.None);

        users.ReceivedCalls().Should().BeEmpty();
    }
}
