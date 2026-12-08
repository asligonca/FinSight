using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Jobs;
using FinSight.Modules.Auth.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using static FinSight.IntegrationTests.Auth.AuthTestSupport;

namespace FinSight.IntegrationTests.Auth;

// RefreshTokenCleanupJob uçtan uca: servis + zaman + gerçek SQL. Sınır '<': tam şu an dolan token KALIR (deleteExpired / isExpired '>=' paritesi)
[Collection(DatabaseCollection.Name)]
public class RefreshTokenCleanupJobIntegrationTests(PostgresTemplateFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 3, 30, 0, TimeSpan.Zero);

    private static async Task RunAsync(TestHarness harness)
    {
        await using var scope = harness.CreateScope();
        await new RefreshTokenCleanupJob(scope.ServiceProvider.GetRequiredService<IRefreshTokenService>(),
            NullLogger<RefreshTokenCleanupJob>.Instance).PurgeExpiredTokensAsync();
    }

    [Fact]
    public async Task Run_deletesExpiredTokens_keepsTheExactBoundaryAndFutureOnes()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var family = Guid.NewGuid();
        var farFuture = Now.AddDays(30);
        await InsertRefreshTokenAsync(db, userId, family, "expired-1s", Now.AddSeconds(-1), farFuture);
        await InsertRefreshTokenAsync(db, userId, family, "expired-old", Now.AddDays(-20), farFuture, usedAt: Now.AddDays(-21));
        await InsertRefreshTokenAsync(db, userId, family, "boundary", Now, farFuture);
        await InsertRefreshTokenAsync(db, userId, family, "valid", Now.AddSeconds(1), farFuture);
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "revoked-but-not-expired", Now.AddDays(5), farFuture, revokedAt: Now.AddDays(-1));

        await RunAsync(harness);

        (await db.StringsAsync("SELECT token_hash FROM refresh_tokens ORDER BY token_hash"))
            .Should().Equal("boundary", "revoked-but-not-expired", "valid");
    }

    [Fact]
    public async Task Run_twice_isIdempotent_andWorksOnAnEmptyTable()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        await RunAsync(harness);   // boş tablo: hata yok
        var userId = await InsertUserAsync(db, "a@example.com");
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "expired", Now.AddDays(-1), Now.AddDays(1));
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "valid", Now.AddDays(1), Now.AddDays(2));

        await RunAsync(harness);
        await RunAsync(harness);

        (await db.StringsAsync("SELECT token_hash FROM refresh_tokens")).Should().Equal("valid");
    }
}
