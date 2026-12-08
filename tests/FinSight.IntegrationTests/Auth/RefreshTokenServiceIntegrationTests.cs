using FinSight.Modules.Auth.Dtos;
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
        var middle = await Service(harness, s => s.RotateAsync(first.RawToken).SessionAsync());
        middle!.RefreshToken.ExpiresAt.Should().Be(Now.AddDays(24));   // kayan süre, sınırın altında
        harness.Clock.Advance(TimeSpan.FromDays(10));
        var rotated = await Service(harness, s => s.RotateAsync(middle.RefreshToken.RawToken).SessionAsync());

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
        var second = (await Service(harness, s => s.RotateAsync(first.RawToken).SessionAsync()))!.RefreshToken;

        var reused = await Service(harness, s => s.RotateAsync(first.RawToken));

        reused.Should().Be(RotationResult.Invalid);   // yarış kaybı DEĞİL: gerçek yeniden kullanım
        // exception FIRLATILMADI: iptal kalıcı (transaction geri alınmadı)
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE revoked_at IS NOT NULL")).Should().Be(2);
        (await Service(harness, s => s.RotateAsync(second.RawToken).SessionAsync())).Should().BeNull();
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

        (await Service(harness, s => s.RotateAsync("yok").SessionAsync())).Should().BeNull();
        (await Service(harness, s => s.RotateAsync(" ").SessionAsync())).Should().BeNull();
        (await Service(harness, s => s.RotateAsync("expired").SessionAsync())).Should().BeNull();
        (await Service(harness, s => s.RotateAsync("revoked").SessionAsync())).Should().BeNull();

        var session = await Service(harness, s => s.StartSessionAsync(userId));
        await db.ExecuteAsync("UPDATE users SET deleted_at = @d WHERE id = @id", ("d", Now.AddDays(-1)), ("id", userId));
        (await Service(harness, s => s.RotateAsync(session.RawToken).SessionAsync())).Should().BeNull();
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

        // Opus bulgusu 9: kaybeden "geçersiz" DEĞİL "yarışı kaybetti" (controller bu yüzden cookie'yi silmez)
        results.Select(r => r.Outcome).Should().BeEquivalentTo([RefreshOutcome.Rotated, RefreshOutcome.LostRace]);
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens")).Should().Be(2);   // eski + TEK yeni token
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE revoked_at IS NOT NULL")).Should().Be(0);   // aile iptal EDİLMEDİ
        var winner = results.Single(r => r.Session is not null).Session!;
        (await Service(harness, s => s.RotateAsync(winner.RefreshToken.RawToken).SessionAsync())).Should().NotBeNull();   // kazananın oturumu çalışır
    }

    [Fact]
    public async Task Rotate_manyRealParallelRefreshes_neverIssueMoreThanOneSuccessor()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var first = await Service(harness, s => s.StartSessionAsync(userId));

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => Service(harness, s => s.RotateAsync(first.RawToken).SessionAsync()))));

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
        (await Service(harness, s => s.RotateAsync(c.RawToken).SessionAsync())).Should().BeNull();

        harness.Clock.Advance(TimeSpan.FromDays(31));
        (await Service(harness, s => s.PurgeExpiredAsync())).Should().Be(3);
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens")).Should().Be(0);
    }

    // ---- Opus bulgusu 2: kullanıcı başına advisory lock (rotate <-> revoke yarışı) ----

    // Başka bir transaction kullanıcının refresh kilidini tutarken ilgili işlem BEKLEMELİ, kilit bırakılınca tamamlanmalı
    private async Task AssertBlockedWhileUserLockIsHeldAsync(Func<TestHarness, long, Task> operation, string label)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        await Service(harness, s => s.StartSessionAsync(userId));

        await using var holder = await db.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var cmd = new Npgsql.NpgsqlCommand("SELECT pg_advisory_xact_lock(@ns, @id)", holder, tx))
        {
            cmd.Parameters.AddWithValue("ns", RefreshTokenRepository.LockNamespace);
            cmd.Parameters.AddWithValue("id", (int)userId);
            await cmd.ExecuteNonQueryAsync();
        }

        var pending = Task.Run(() => operation(harness, userId));
        var finishedEarly = await Task.WhenAny(pending, Task.Delay(TimeSpan.FromMilliseconds(800))) == pending;
        finishedEarly.Should().BeFalse($"{label} kullanıcı kilidini beklemeli");

        await tx.CommitAsync();
        await pending.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public Task RevokeAllForUser_waitsForTheUsersRefreshLock()
        => AssertBlockedWhileUserLockIsHeldAsync((h, id) => Service(h, async s => { await s.RevokeAllForUserAsync(id); return 0; }), "RevokeAllForUser");

    [Fact]
    public async Task RevokeSession_waitsForTheUsersRefreshLock()
    {
        string raw = null!;
        await AssertBlockedWhileUserLockIsHeldAsync(async (h, id) =>
        {
            raw = (await Service(h, s => s.StartSessionAsync(id))).RawToken;
            await Service(h, async s => { await s.RevokeSessionAsync(raw); return 0; });
        }, "RevokeSession");
    }

    [Fact]
    public async Task Rotate_waitsForTheUsersRefreshLock()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var session = await Service(harness, s => s.StartSessionAsync(userId));

        await using var holder = await db.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var cmd = new Npgsql.NpgsqlCommand("SELECT pg_advisory_xact_lock(@ns, @id)", holder, tx))
        {
            cmd.Parameters.AddWithValue("ns", RefreshTokenRepository.LockNamespace);
            cmd.Parameters.AddWithValue("id", (int)userId);
            await cmd.ExecuteNonQueryAsync();
        }

        var pending = Task.Run(() => Service(harness, s => s.RotateAsync(session.RawToken).SessionAsync()));
        (await Task.WhenAny(pending, Task.Delay(TimeSpan.FromMilliseconds(800)))).Should().NotBe(pending, "Rotate kullanıcı kilidini beklemeli");
        await tx.CommitAsync();
        (await pending.WaitAsync(TimeSpan.FromSeconds(10))).Should().NotBeNull();
    }

    [Fact]
    public async Task Rotate_racingWithRevokeAll_neverLeavesAnActiveTokenBehind()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);

        for (var i = 0; i < 25; i++)
        {
            var userId = await InsertUserAsync(db, $"race{i}@example.com", verified: true);
            var session = await Service(harness, s => s.StartSessionAsync(userId));

            await Task.WhenAll(
                Task.Run(() => Service(harness, s => s.RotateAsync(session.RawToken).SessionAsync())),
                Task.Run(() => Service(harness, async s => { await s.RevokeAllForUserAsync(userId); return 0; })));

            (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE user_id = @u AND revoked_at IS NULL AND used_at IS NULL", ("u", userId)))
                .Should().Be(0, $"yineleme {i}: iptalden kaçan token kalmamalı");
        }
    }
}
