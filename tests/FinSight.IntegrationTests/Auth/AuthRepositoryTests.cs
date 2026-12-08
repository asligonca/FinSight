using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Repositories;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static FinSight.IntegrationTests.Auth.AuthTestSupport;

namespace FinSight.IntegrationTests.Auth;

// Java'da repository testi yok; üç repository'nin tüm sorguları gerçek PostgreSQL'de (+ @Modifying -> ExecuteUpdate/Delete)
[Collection(DatabaseCollection.Name)]
public class AuthRepositoryTests(PostgresTemplateFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2099, 12, 7, 12, 0, 0, TimeSpan.Zero); // gerçek saatten (created_at) sonra olmalı; sabit tarih zamanla geçmişte kalıp check kısıtını bozmasın

    // ---------- UserIdentityRepository ----------

    [Fact]
    public async Task Identities_addAndFind_storeEnumNameAndTimestampsFromTimeProvider()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");

        await WithScopeAsync(harness, async sp =>
        {
            var repo = sp.GetRequiredService<IUserIdentityRepository>();
            var local = UserIdentity.Local(userId, "hash-1");
            local.RecordLogin(Now.AddMinutes(-5));
            repo.Add(local);
            repo.Add(UserIdentity.External(userId, AuthProvider.GOOGLE, "sub-1"));
            await sp.GetRequiredService<FinSightDbContext>().SaveChangesAsync();
        });

        (await db.StringsAsync("SELECT provider FROM user_identities ORDER BY id")).Should().Equal("LOCAL", "GOOGLE");
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM user_identities WHERE provider = 'LOCAL'")).Should().Be(Now);
        (await db.ScalarAsync<DateTimeOffset>("SELECT last_login_at FROM user_identities WHERE provider = 'LOCAL'")).Should().Be(Now.AddMinutes(-5));

        await WithScopeAsync(harness, async sp =>
        {
            var repo = sp.GetRequiredService<IUserIdentityRepository>();
            (await repo.FindByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, default))!.PasswordHash.Should().Be("hash-1");
            (await repo.FindByUserIdAndProviderAsync(userId, AuthProvider.APPLE, default)).Should().BeNull();
            (await repo.FindByProviderAndProviderUserIdAsync(AuthProvider.GOOGLE, "sub-1", default))!.UserId.Should().Be(userId);
            (await repo.FindByProviderAndProviderUserIdAsync(AuthProvider.GOOGLE, "yok", default)).Should().BeNull();
            (await repo.FindAllByUserIdAsync(userId, default)).Select(i => i.Provider).Should().Equal(AuthProvider.LOCAL, AuthProvider.GOOGLE);
            (await repo.FindAllByUserIdAsync(userId + 99, default)).Should().BeEmpty();
        });
    }

    [Fact]
    public async Task Identities_dirtyCheckingPersistsPasswordAndLoginChanges()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        await InsertLocalIdentityAsync(db, userId, "eski");

        await WithScopeAsync(harness, async sp =>
        {
            var identity = (await sp.GetRequiredService<IUserIdentityRepository>().FindByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, default))!;
            identity.ChangePassword("yeni");
            identity.RecordLogin(Now);
            await sp.GetRequiredService<FinSightDbContext>().SaveChangesAsync();
        });

        (await db.ScalarAsync<string>("SELECT password_hash FROM user_identities")).Should().Be("yeni");
        (await db.ScalarAsync<DateTimeOffset>("SELECT last_login_at FROM user_identities")).Should().Be(Now);
    }

    [Fact]
    public async Task Identities_deleteByUserIdAndProvider_deletesOnlyThatProviderAndReturnsCount()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var other = await InsertUserAsync(db, "b@example.com");
        await InsertLocalIdentityAsync(db, userId);
        await InsertLocalIdentityAsync(db, other);
        await db.ExecuteAsync("INSERT INTO user_identities (user_id, provider, provider_user_id) VALUES (@u, 'GOOGLE', 's')", ("u", userId));

        var deleted = await WithScopeAsync(harness, sp =>
            sp.GetRequiredService<IUserIdentityRepository>().DeleteByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, default));

        deleted.Should().Be(1);
        (await db.StringsAsync("SELECT user_id || ':' || provider FROM user_identities ORDER BY id"))
            .Should().Equal($"{other}:LOCAL", $"{userId}:GOOGLE");
    }

    // ---------- user_identities kısıtları ----------

    [Fact]
    public async Task IdentityConstraints_areEnforcedWithTheirExactNames()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await InsertUserAsync(db, "a@example.com");
        var other = await InsertUserAsync(db, "b@example.com");
        await InsertLocalIdentityAsync(db, userId);
        await db.ExecuteAsync("INSERT INTO user_identities (user_id, provider, provider_user_id) VALUES (@u, 'GOOGLE', 'sub')", ("u", userId));

        (await ExpectViolationAsync(db, "INSERT INTO user_identities (user_id, provider) VALUES (@u, 'LOCAL')", ("u", other)))
            .ConstraintName.Should().Be("chk_user_identities_local_password");
        (await ExpectViolationAsync(db, "INSERT INTO user_identities (user_id, provider) VALUES (@u, 'GOOGLE')", ("u", other)))
            .ConstraintName.Should().Be("chk_user_identities_external_puid");
        (await ExpectViolationAsync(db, "INSERT INTO user_identities (user_id, provider, provider_user_id) VALUES (@u, 'FACEBOOK', 'x')", ("u", other)))
            .ConstraintName.Should().Be("chk_user_identities_provider");
        (await ExpectViolationAsync(db, "INSERT INTO user_identities (user_id, provider, password_hash) VALUES (@u, 'LOCAL', 'h')", ("u", userId)))
            .ConstraintName.Should().Be("uk_user_identities_user_provider");
        (await ExpectViolationAsync(db, "INSERT INTO user_identities (user_id, provider, provider_user_id) VALUES (@u, 'GOOGLE', 'sub')", ("u", other)))
            .ConstraintName.Should().Be("uk_user_identities_provider_puid");
        (await ExpectViolationAsync(db, "INSERT INTO user_identities (user_id, provider, password_hash) VALUES (999999, 'LOCAL', 'h')"))
            .ConstraintName.Should().Be("fk_user_identities_user");
    }

    // ---------- EmailVerificationTokenRepository ----------

    [Fact]
    public async Task VerificationTokens_findQueries_deleteUnusedKeepsUsedTokens()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var other = await InsertUserAsync(db, "b@example.com");
        await InsertVerificationTokenAsync(db, userId, "a@example.com", "used-hash", Now.AddDays(1), usedAt: Now.AddHours(-1));
        await InsertVerificationTokenAsync(db, userId, "a@example.com", "active-hash", Now.AddDays(1));
        await InsertVerificationTokenAsync(db, other, "b@example.com", "other-hash", Now.AddDays(1));

        await WithScopeAsync(harness, async sp =>
        {
            var repo = sp.GetRequiredService<IEmailVerificationTokenRepository>();
            (await repo.FindByTokenHashAsync("used-hash", default))!.IsUsed.Should().BeTrue();
            (await repo.FindByTokenHashAsync("yok", default)).Should().BeNull();
            (await repo.FindByUserIdAndUsedAtIsNullAsync(userId, default))!.TokenHash.Should().Be("active-hash");
            (await repo.FindByUserIdAndUsedAtIsNullAsync(other + 50, default)).Should().BeNull();
        });

        var deleted = await WithScopeAsync(harness, sp =>
            sp.GetRequiredService<IEmailVerificationTokenRepository>().DeleteUnusedByUserIdAsync(userId, default));

        deleted.Should().Be(1);
        (await db.StringsAsync("SELECT token_hash FROM email_verification_tokens ORDER BY id")).Should().Equal("used-hash", "other-hash");
    }

    [Fact]
    public async Task VerificationTokens_dirtyCheckingMarksUsed_andCreatedAtComesFromTimeProvider()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");

        await WithScopeAsync(harness, async sp =>
        {
            var repo = sp.GetRequiredService<IEmailVerificationTokenRepository>();
            repo.Add(EmailVerificationToken.Issue(userId, "a@example.com", "h1", Now.AddDays(1)));
            await repo.SaveChangesAsync(default);
        });
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM email_verification_tokens")).Should().Be(Now);

        await WithScopeAsync(harness, async sp =>
        {
            var token = (await sp.GetRequiredService<IEmailVerificationTokenRepository>().FindByTokenHashAsync("h1", default))!;
            token.MarkUsed(Now.AddMinutes(1));
            await sp.GetRequiredService<FinSightDbContext>().SaveChangesAsync();
        });
        (await db.ScalarAsync<DateTimeOffset>("SELECT used_at FROM email_verification_tokens")).Should().Be(Now.AddMinutes(1));
    }

    [Fact]
    public async Task VerificationTokenConstraints_partialUniqueIndexAllowsOneUnusedTokenPerUser()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await InsertUserAsync(db, "a@example.com");
        var other = await InsertUserAsync(db, "b@example.com");
        await InsertVerificationTokenAsync(db, userId, "a@example.com", "h1", Now.AddDays(1));

        // aynı kullanıcıya ikinci KULLANILMAMIŞ token: partial unique index
        (await ExpectViolationAsync(db,
            "INSERT INTO email_verification_tokens (user_id, email, token_hash, expires_at) VALUES (@u, 'a@example.com', 'h2', now() + interval '1 day')", ("u", userId)))
            .ConstraintName.Should().Be("uk_email_verification_tokens_user_active");
        // kullanılmış token'lar sınırsız, başka kullanıcı serbest
        await InsertVerificationTokenAsync(db, userId, "a@example.com", "used-1", Now.AddDays(1), usedAt: Now);
        await InsertVerificationTokenAsync(db, userId, "a@example.com", "used-2", Now.AddDays(1), usedAt: Now);
        await InsertVerificationTokenAsync(db, other, "b@example.com", "h3", Now.AddDays(1));

        (await ExpectViolationAsync(db,
            "INSERT INTO email_verification_tokens (user_id, email, token_hash, expires_at, used_at) VALUES (@u, 'b@example.com', 'h3', now() + interval '1 day', now())", ("u", other)))
            .ConstraintName.Should().Be("uk_email_verification_tokens_token_hash");
        (await ExpectViolationAsync(db,
            "INSERT INTO email_verification_tokens (user_id, email, token_hash, expires_at, created_at) VALUES (@u, 'b@example.com', 'h4', TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00')", ("u", other)))
            .ConstraintName.Should().Be("chk_email_verification_tokens_expires");
        (await ExpectViolationAsync(db,
            "INSERT INTO email_verification_tokens (user_id, email, token_hash, expires_at) VALUES (999999, 'x@example.com', 'h5', now() + interval '1 day')"))
            .ConstraintName.Should().Be("fk_email_verification_tokens_user");
    }

    [Fact]
    public async Task VerificationTokens_lockUser_runsInsideTransaction()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);

        await WithScopeAsync(harness, async sp =>
        {
            await sp.GetRequiredService<IUnitOfWork>().ExecuteAsync(
                ct => sp.GetRequiredService<IEmailVerificationTokenRepository>().LockUserAsync(42, ct));
        });
    }

    // ---------- RefreshTokenRepository ----------

    [Fact]
    public async Task RefreshTokens_addFindRevokeFamilyAndAll_updateOnlyUnrevokedRows()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var other = await InsertUserAsync(db, "b@example.com");
        var family1 = Guid.NewGuid();
        var family2 = Guid.NewGuid();
        var earlier = Now.AddDays(-1);
        await InsertRefreshTokenAsync(db, userId, family1, "f1-a", Now.AddDays(5), Now.AddDays(20), usedAt: earlier);
        await InsertRefreshTokenAsync(db, userId, family1, "f1-b", Now.AddDays(5), Now.AddDays(20));
        await InsertRefreshTokenAsync(db, userId, family1, "f1-old", Now.AddDays(5), Now.AddDays(20), revokedAt: earlier);
        await InsertRefreshTokenAsync(db, userId, family2, "f2-a", Now.AddDays(5), Now.AddDays(20));
        await InsertRefreshTokenAsync(db, other, Guid.NewGuid(), "o-a", Now.AddDays(5), Now.AddDays(20));

        await WithScopeAsync(harness, async sp =>
        {
            var repo = sp.GetRequiredService<IRefreshTokenRepository>();
            (await repo.FindByTokenHashAsync("f1-a", default))!.FamilyId.Should().Be(family1);
            (await repo.FindByTokenHashAsync("yok", default)).Should().BeNull();
            (await repo.RevokeFamilyAsync(family1, Now, default)).Should().Be(2);   // zaten iptal edilen satır sayılmaz
        });
        (await db.ScalarAsync<DateTimeOffset>("SELECT revoked_at FROM refresh_tokens WHERE token_hash = 'f1-old'")).Should().Be(earlier);
        (await db.ScalarAsync<DateTimeOffset>("SELECT revoked_at FROM refresh_tokens WHERE token_hash = 'f1-a'")).Should().Be(Now);

        var revokedForUser = await WithScopeAsync(harness, sp => sp.GetRequiredService<IRefreshTokenRepository>().RevokeAllForUserAsync(userId, Now.AddHours(1), default));

        revokedForUser.Should().Be(1);   // yalnız f2-a kaldı
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE revoked_at IS NULL")).Should().Be(1);   // diğer kullanıcının satırı
    }

    [Fact]
    public async Task RefreshTokens_dirtyCheckingIsOffForFind_andNewTokenGetsCreatedAtFromTimeProvider()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");

        await WithScopeAsync(harness, async sp =>
        {
            sp.GetRequiredService<IRefreshTokenRepository>().Add(RefreshToken.Issue(userId, Guid.NewGuid(), "h1", Now.AddDays(14), Now.AddDays(30)));
            await sp.GetRequiredService<FinSightDbContext>().SaveChangesAsync();
        });
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM refresh_tokens")).Should().Be(Now);

        await WithScopeAsync(harness, async sp =>
        {
            var context = sp.GetRequiredService<FinSightDbContext>();
            var token = (await sp.GetRequiredService<IRefreshTokenRepository>().FindByTokenHashAsync("h1", default))!;
            context.ChangeTracker.Entries<RefreshToken>().Should().BeEmpty();   // izlenmez: used_at yalnız atomik UPDATE ile yazılır
            token.MarkUsed(Now);
            await context.SaveChangesAsync();
        });
        (await db.ScalarAsync<DateTimeOffset?>("SELECT used_at FROM refresh_tokens")).Should().BeNull();
    }

    [Fact]
    public async Task RefreshTokens_markUsedIfUnused_isAtomic_secondCallAffectsNothing()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        var id = await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "h1", Now.AddDays(5), Now.AddDays(20));
        var revokedId = await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "h2", Now.AddDays(5), Now.AddDays(20), revokedAt: Now);

        var first = await WithScopeAsync(harness, sp => sp.GetRequiredService<IRefreshTokenRepository>().MarkUsedIfUnusedAsync(id, Now, default));
        var second = await WithScopeAsync(harness, sp => sp.GetRequiredService<IRefreshTokenRepository>().MarkUsedIfUnusedAsync(id, Now.AddMinutes(1), default));
        var revoked = await WithScopeAsync(harness, sp => sp.GetRequiredService<IRefreshTokenRepository>().MarkUsedIfUnusedAsync(revokedId, Now, default));

        (first, second, revoked).Should().Be((1, 0, 0));
        (await db.ScalarAsync<DateTimeOffset>("SELECT used_at FROM refresh_tokens WHERE id = @id", ("id", id))).Should().Be(Now);
    }

    [Fact]
    public async Task RefreshTokens_deleteExpired_usesStrictLessThanOnBothColumns()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "a@example.com");
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "expired", Now.AddSeconds(-1), Now.AddDays(1));
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "family-expired", Now.AddSeconds(-2), Now.AddSeconds(-1));
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "exactly-now", Now, Now);   // '<': tam şimdi SİLİNMEZ (Java gibi)
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "alive", Now.AddDays(1), Now.AddDays(2));

        var deleted = await WithScopeAsync(harness, sp => sp.GetRequiredService<IRefreshTokenRepository>().DeleteExpiredAsync(Now, default));

        deleted.Should().Be(2);
        (await db.StringsAsync("SELECT token_hash FROM refresh_tokens ORDER BY id")).Should().Equal("exactly-now", "alive");
    }

    [Fact]
    public async Task RefreshTokenConstraints_areEnforcedWithTheirExactNames()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await InsertUserAsync(db, "a@example.com");
        await InsertRefreshTokenAsync(db, userId, Guid.NewGuid(), "h1", Now.AddDays(1), Now.AddDays(2));

        (await ExpectViolationAsync(db,
            "INSERT INTO refresh_tokens (user_id, family_id, token_hash, expires_at, family_expires_at) VALUES (@u, @f, 'h1', now(), now())", ("u", userId), ("f", Guid.NewGuid())))
            .ConstraintName.Should().Be("uk_refresh_tokens_token_hash");
        (await ExpectViolationAsync(db,
            "INSERT INTO refresh_tokens (user_id, family_id, token_hash, expires_at, family_expires_at) VALUES (@u, @f, 'h2', now() + interval '2 day', now() + interval '1 day')", ("u", userId), ("f", Guid.NewGuid())))
            .ConstraintName.Should().Be("chk_refresh_tokens_expires");
        (await ExpectViolationAsync(db,
            "INSERT INTO refresh_tokens (user_id, family_id, token_hash, expires_at, family_expires_at) VALUES (999999, @f, 'h3', now(), now())", ("f", Guid.NewGuid())))
            .ConstraintName.Should().Be("fk_refresh_tokens_user");
    }

    // ---------- ON DELETE CASCADE ----------

    [Fact]
    public async Task DeletingUser_cascadesToIdentitiesVerificationTokensAndRefreshTokens()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var userId = await InsertUserAsync(db, "a@example.com");
        var other = await InsertUserAsync(db, "b@example.com");
        foreach (var id in new[] { userId, other })
        {
            await InsertLocalIdentityAsync(db, id);
            await InsertVerificationTokenAsync(db, id, $"{id}@example.com", $"v{id}", Now.AddDays(1));
            await InsertRefreshTokenAsync(db, id, Guid.NewGuid(), $"r{id}", Now.AddDays(1), Now.AddDays(2));
        }

        await db.ExecuteAsync("DELETE FROM users WHERE id = @id", ("id", userId));

        foreach (var table in new[] { "user_identities", "email_verification_tokens", "refresh_tokens" })
        {
            (await db.ScalarAsync<long>($"SELECT count(*) FROM {table} WHERE user_id = @id", ("id", userId))).Should().Be(0, table);
            (await db.ScalarAsync<long>($"SELECT count(*) FROM {table} WHERE user_id = @id", ("id", other))).Should().Be(1, table);
        }
    }
}
