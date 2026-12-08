using FinSight.IntegrationTests.Support;
using FinSight.Modules.User.Jobs;
using FinSight.Modules.User.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinSight.IntegrationTests.Users;

// AccountPurgeJob uçtan uca: politika + zaman + servis + gerçek SQL. 30 günlük bekleme süresi
[Collection(DatabaseCollection.Name)]
public class AccountPurgeJobIntegrationTests(PostgresTemplateFixture fixture)
{
    [Fact]
    public async Task Run_purgesAccountsWhoseGracePeriodHasPassed_andKeepsTheRest()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var now = DateTimeOffset.Parse("2027-01-10T03:00:00Z");
        await using var harness = UserTestSupport.CreateHarness(db, now);
        // cutoff = 2026-12-11T03:00:00Z
        await UserTestSupport.InsertUserAsync(db, "expired@example.com", deletedAt: DateTimeOffset.Parse("2026-12-11T02:59:59Z"));
        await UserTestSupport.InsertUserAsync(db, "exact@example.com", deletedAt: DateTimeOffset.Parse("2026-12-11T03:00:00Z"));
        await UserTestSupport.InsertUserAsync(db, "waiting@example.com", deletedAt: DateTimeOffset.Parse("2026-12-20T00:00:00Z"));
        await UserTestSupport.InsertUserAsync(db, "active@example.com");

        await using (var scope = harness.CreateScope())
        {
            var job = new AccountPurgeJob(
                scope.ServiceProvider.GetRequiredService<IUserService>(),
                new AccountDeletionPolicy(TimeSpan.FromDays(30)),
                harness.Clock,
                NullLogger<AccountPurgeJob>.Instance);
            await job.PurgeExpiredAccountsAsync();
        }

        (await db.StringsAsync("SELECT email FROM users ORDER BY email")).Should().Equal("active@example.com", "exact@example.com", "waiting@example.com");
    }

    [Fact]
    public async Task Run_twice_isIdempotent()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, DateTimeOffset.Parse("2027-01-10T03:00:00Z"));
        await UserTestSupport.InsertUserAsync(db, "expired@example.com", deletedAt: DateTimeOffset.Parse("2026-11-01T00:00:00Z"));
        await UserTestSupport.InsertUserAsync(db, "active@example.com");

        for (var i = 0; i < 2; i++)
        {
            await using var scope = harness.CreateScope();
            await new AccountPurgeJob(scope.ServiceProvider.GetRequiredService<IUserService>(),
                new AccountDeletionPolicy(TimeSpan.FromDays(30)), harness.Clock, NullLogger<AccountPurgeJob>.Instance).PurgeExpiredAccountsAsync();
        }

        (await db.StringsAsync("SELECT email FROM users")).Should().Equal("active@example.com");
    }
}
