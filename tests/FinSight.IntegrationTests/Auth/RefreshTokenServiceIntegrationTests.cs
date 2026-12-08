using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Services;
using Microsoft.Extensions.DependencyInjection;
using static FinSight.IntegrationTests.Auth.AuthTestSupport;

namespace FinSight.IntegrationTests.Auth;

// RefreshTokenService + gerçek UnitOfWork + gerçek PostgreSQL: rotation, reuse tespiti ve eşzamanlı refresh (Java hatası #3)
[Collection(DatabaseCollection.Name)]
public class RefreshTokenServiceIntegrationTests(PostgresTemplateFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static Task<T> Service<T>(TestHarness harness, Func<IRefreshTokenService, Task<T>> action)
        => WithScopeAsync(harness, sp => action(sp.GetRequiredService<IRefreshTokenService>()));

    [Fact]
    public async Task StartSession_thenRotate_chainsTokensInOneFamilyAndNeverExtendsTheAbsoluteLimit()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com", verified: true);

        var first = await Service(harness, s => s.StartSessionAsync(userId));
        first.ExpiresAt.Should().Be(Now + RefreshTtl);
        harness.Clock.Advance(TimeSpan.FromDays(10));
        var middle = await Service(harness, s => s.RotateAsync(first.RawToken));
        middle!.RefreshToken.ExpiresAt.Should().Be(Now.AddDays(24));   // kayan süre, sınırın altında
        harness.Clock.Advance(TimeSpan.FromDays(10));
        var rotated = await Service(harness, s => s.RotateAsync(middle.RefreshToken.RawToken));

        rotated.Should().NotBeNull();
        rotated!.UserId.Should().Be(userId);
        rotated.EmailVerified.Should().BeTrue();
        rotated.RefreshToken.RawToken.Should().NotBe(first.RawToken);
        // 20. günde kayan süre 34. gün olurdu ama ailenin mutlak sınırı 30. gün
        rotated.RefreshToken.ExpiresAt.Should().Be(Now + RefreshAbsoluteTtl);
        (await db.ScalarAsync<long>("SELECT count(DISTINCT family_id) FROM refresh_tokens")).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE used_at IS NOT NULL")).Should().Be(2);
        (await db.ScalarAsync<DateTimeOffset>("SELECT max(used_at) FROM refresh_tokens")).Should().Be(Now.AddDays(20));
        // DB'de ham değer yok, yalnız 64 haneli hash
        (await db.StringsAsync("SELECT token_hash FROM refresh_tokens")).Should().AllSatisfy(h => h.Should().HaveLength(64).And.NotBe(first.RawToken));
    }

    [Fact]
    public async Task Rotate_reusedToken_revokesTheWholeFamilyIncludingTheNewToken_andCommitsTheRevocation()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var first = await Service(harness, s => s.StartSessionAsync(userId));
        var second = (await Service(harness, s => s.RotateAsync(first.RawToken)))!.RefreshToken;

        var reused = await Service(harness, s => s.RotateAsync(first.RawToken));

        reused.Should().BeNull();
        // exception FIRLATILMADI: iptal kalıcı (transaction geri alınmadı)
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE revoked_at IS NOT NULL")).Should().Be(2);
        (await Service(harness, s => s.RotateAsync(second.RawToken))).Should().BeNull();
    }

    [Fact]
    public async Task Rotate_unknownBlankExpiredRevokedAndPendingDeletion_allReturnNull()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var generator = harness.CreateScope().ServiceProvider.GetRequiredService<FinSight.Modules.Auth.Security.IVerificationTokenGenerator>();
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), generator.Hash("expired"), Now.AddSeconds(-1), Now.AddDays(1));
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), generator.Hash("revoked"), Now.AddDays(1), Now.AddDays(2), revokedAt: Now.AddMinutes(-1));

        (await Service(harness, s => s.RotateAsync("yok"))).Should().BeNull();
        (await Service(harness, s => s.RotateAsync(" "))).Should().BeNull();
        (await Service(harness, s => s.RotateAsync("expired"))).Should().BeNull();
        (await Service(harness, s => s.RotateAsync("revoked"))).Should().BeNull();

        var session = await Service(harness, s => s.StartSessionAsync(userId));
        await db.ExecuteAsync("UPDATE users SET deleted_at = @d WHERE id = @id", ("d", Now.AddDays(-1)), ("id", userId));
        (await Service(harness, s => s.RotateAsync(session.RawToken))).Should().BeNull();
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE revoked_at IS NOT NULL AND token_hash = @h", ("h", generator.Hash(session.RawToken)))).Should().Be(1);
    }

    [Fact]
    public async Task Rotate_twoConcurrentRefreshesWithTheSameToken_onlyOneSucceedsAndFamilyIsNotRevoked()
    {
        // Java hatası #3: iki istek de token'ı "kullanılmamış" okur (bariyer bunu garanti eder); atomik UPDATE yalnız birine 1 satır verir
        await using var db = await fixture.CreateDatabaseAsync();
        var barrier = new AsyncBarrier(2);
        await using var harness = CreateHarness(db, Now, services => services.AddScoped<IRefreshTokenRepository>(sp =>
            new BarrierRefreshTokenRepository(ActivatorUtilities.CreateInstance<RefreshTokenRepository>(sp), barrier)));
        var userId = await InsertUserAsync(db, "a@example.com");
        var first = await Service(harness, s => s.StartSessionAsync(userId));

        var results = await Task.WhenAll(
            Task.Run(() => Service(harness, s => s.RotateAsync(first.RawToken))),
            Task.Run(() => Service(harness, s => s.RotateAsync(first.RawToken))));

        results.Count(r => r is not null).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens")).Should().Be(2);   // eski + TEK yeni token
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE revoked_at IS NOT NULL")).Should().Be(0);   // aile iptal EDİLMEDİ
        var winner = results.Single(r => r is not null)!;
        (await Service(harness, s => s.RotateAsync(winner.RefreshToken.RawToken))).Should().NotBeNull();   // kazananın oturumu çalışır
    }

    [Fact]
    public async Task Rotate_manyRealParallelRefreshes_neverIssueMoreThanOneSuccessor()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var first = await Service(harness, s => s.StartSessionAsync(userId));

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => Service(harness, s => s.RotateAsync(first.RawToken)))));

        // sıra gecikmesiyle bazıları "yeniden kullanım" olarak aileyi iptal edebilir; ama ikinci bir geçerli halef ASLA çıkmaz
        results.Count(r => r is not null).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens")).Should().Be(2);
    }

    [Fact]
    public async Task RevokeSession_revokeAll_andPurge_workEndToEnd()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var a = await Service(harness, s => s.StartSessionAsync(userId));
        await Service(harness, s => s.StartSessionAsync(userId));
        var c = await Service(harness, s => s.StartSessionAsync(userId));

        await Service(harness, async s => { await s.RevokeSessionAsync(a.RawToken); return 0; });
        await Service(harness, async s => { await s.RevokeSessionAsync("bilinmeyen"); await s.RevokeSessionAsync(null); return 0; });
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE revoked_at IS NOT NULL")).Should().Be(1);

        await Service(harness, async s => { await s.RevokeAllForUserAsync(userId); return 0; });
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE revoked_at IS NULL")).Should().Be(0);
        (await Service(harness, s => s.RotateAsync(c.RawToken))).Should().BeNull();

        harness.Clock.Advance(TimeSpan.FromDays(31));
        (await Service(harness, s => s.PurgeExpiredAsync())).Should().Be(3);
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens")).Should().Be(0);
    }
}
