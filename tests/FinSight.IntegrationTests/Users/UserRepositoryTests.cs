using FinSight.IntegrationTests.Support;
using FinSight.Modules.User.Repositories;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.IntegrationTests.Users;

// Java'da repository testi yok; sorguların (existsByEmail, findByEmail, findById, save/flush, bulk DELETE) gerçek PostgreSQL'de doğruluğu
[Collection(DatabaseCollection.Name)]
public class UserRepositoryTests(PostgresTemplateFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, 678, TimeSpan.Zero);

    private static async Task<T> InScopeAsync<T>(TestHarness harness, Func<IUserRepository, FinSightDbContext, Task<T>> action)
    {
        await using var scope = harness.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IUserRepository>(), scope.ServiceProvider.GetRequiredService<FinSightDbContext>());
    }

    [Fact]
    public async Task Add_andSave_insertsRowWithIdentityAndTimestampsFromTimeProvider()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var user = UserEntity.Create("Ayşe", "Yılmaz", "ayse@example.com");

        await InScopeAsync(harness, async (repo, _) =>
        {
            repo.Add(user);
            await repo.SaveChangesAsync(default);
            return 0;
        });

        user.Id.Should().BeGreaterThan(0);
        user.CreatedAt.Should().Be(Now);
        user.UpdatedAt.Should().Be(Now);
        (await db.ScalarAsync<string>("SELECT first_name || '|' || last_name || '|' || email FROM users WHERE id = @id", ("id", user.Id)))
            .Should().Be("Ayşe|Yılmaz|ayse@example.com");
        (await db.ScalarAsync<bool>("SELECT email_verified FROM users WHERE id = @id", ("id", user.Id))).Should().BeFalse();
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM users WHERE id = @id", ("id", user.Id))).Should().Be(Now);
    }

    [Fact]
    public async Task FindById_loadsAllColumnsIncludingDateAndInstants()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = await db.ScalarAsync<long>(
            "INSERT INTO users (first_name, last_name, email, pending_email, phone, birthday, email_verified, deleted_at) "
            + "VALUES ('Ayşe', 'Yılmaz', 'a@example.com', 'b@example.com', '+905551234567', DATE '1995-04-20', TRUE, TIMESTAMPTZ '2026-12-05 12:00:00+00') RETURNING id");

        var user = await InScopeAsync(harness, (repo, _) => repo.FindByIdAsync(id, default));

        user.Should().NotBeNull();
        user!.FirstName.Should().Be("Ayşe");
        user.LastName.Should().Be("Yılmaz");
        user.Email.Should().Be("a@example.com");
        user.PendingEmail.Should().Be("b@example.com");
        user.Phone.Should().Be("+905551234567");
        user.Birthday.Should().Be(new DateOnly(1995, 4, 20));
        user.EmailVerified.Should().BeTrue();
        user.DeletedAt.Should().Be(DateTimeOffset.Parse("2026-12-05T12:00:00Z"));
        user.DeletedAt!.Value.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task FindById_missing_returnsNull()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);

        (await InScopeAsync(harness, (repo, _) => repo.FindByIdAsync(12345, default))).Should().BeNull();
    }

    [Fact]
    public async Task ExistsByEmail_andFindByEmail_matchExactEmailOnly()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        var id = await UserTestSupport.InsertUserAsync(db, "ayse@example.com");

        await InScopeAsync(harness, async (repo, _) =>
        {
            (await repo.ExistsByEmailAsync("ayse@example.com", default)).Should().BeTrue();
            (await repo.ExistsByEmailAsync("baska@example.com", default)).Should().BeFalse();
            // Hibernate gibi büyük/küçük harf duyarlı: normalleştirme servisin işi (repository'nin değil)
            (await repo.ExistsByEmailAsync("AYSE@example.com", default)).Should().BeFalse();
            (await repo.FindByEmailAsync("ayse@example.com", default))!.Id.Should().Be(id);
            (await repo.FindByEmailAsync("yok@example.com", default)).Should().BeNull();
            (await repo.FindIdByEmailAsync("ayse@example.com", default)).Should().Be(id);
            (await repo.FindIdByEmailAsync("yok@example.com", default)).Should().BeNull();
            return 0;
        });
    }

    [Fact]
    public async Task ExistsByEmail_ignoresPendingEmailColumn()
    {
        // existsByEmail yalnız email kolonuna bakar (Java derived query); bekleyen adres "alınmış" sayılmaz
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await db.ExecuteAsync("INSERT INTO users (first_name, email, pending_email) VALUES ('A', 'a@example.com', 'bekleyen@example.com')");

        (await InScopeAsync(harness, (repo, _) => repo.ExistsByEmailAsync("bekleyen@example.com", default))).Should().BeFalse();
    }

    [Fact]
    public async Task Save_duplicateEmail_violatesUkUsersEmail()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await UserTestSupport.InsertUserAsync(db, "ayse@example.com");

        var act = () => InScopeAsync(harness, async (repo, _) =>
        {
            repo.Add(UserEntity.Create("Başka", null, "ayse@example.com"));
            await repo.SaveChangesAsync(default);
            return 0;
        });

        var pg = (await act.Should().ThrowAsync<DbUpdateException>()).Which.InnerException.Should().BeOfType<PostgresException>().Which;
        pg.SqlState.Should().Be("23505");
        pg.ConstraintName.Should().Be("uk_users_email");
    }

    [Fact]
    public async Task Save_duplicatePhone_violatesUkUsersPhone_butManyNullPhonesAreFine()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await UserTestSupport.InsertUserAsync(db, "a@example.com", phone: "+905551234567");
        await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await UserTestSupport.InsertUserAsync(db, "c@example.com");   // iki NULL telefon sorun değil

        var act = () => InScopeAsync(harness, async (repo, _) =>
        {
            var user = (await repo.FindByEmailAsync("b@example.com", default))!;
            user.ChangePhone("+905551234567");
            await repo.SaveChangesAsync(default);
            return 0;
        });

        (await act.Should().ThrowAsync<DbUpdateException>()).Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.ConstraintName.Should().Be("uk_users_phone");
    }

    [Fact]
    public async Task Save_modifiedUser_updatesOnlyUpdatedAtNotCreatedAt()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var createdAt = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        await db.ExecuteAsync("INSERT INTO users (first_name, email, created_at, updated_at) VALUES ('A', 'a@example.com', @c, @c)", ("c", createdAt));
        await using var harness = UserTestSupport.CreateHarness(db, Now);

        await InScopeAsync(harness, async (repo, _) =>
        {
            var user = (await repo.FindByEmailAsync("a@example.com", default))!;
            user.ChangeFirstName("Fatma");
            await repo.SaveChangesAsync(default);
            return 0;
        });

        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM users")).Should().Be(createdAt);
        (await db.ScalarAsync<DateTimeOffset>("SELECT updated_at FROM users")).Should().Be(Now);
        (await db.ScalarAsync<string>("SELECT first_name FROM users")).Should().Be("Fatma");
    }

    [Fact]
    public async Task Save_unmodifiedUser_doesNotTouchUpdatedAt()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        var createdAt = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        await db.ExecuteAsync("INSERT INTO users (first_name, email, created_at, updated_at) VALUES ('A', 'a@example.com', @c, @c)", ("c", createdAt));
        await using var harness = UserTestSupport.CreateHarness(db, Now);

        await InScopeAsync(harness, async (repo, _) =>
        {
            await repo.FindByEmailAsync("a@example.com", default);
            await repo.SaveChangesAsync(default);
            return 0;
        });

        (await db.ScalarAsync<DateTimeOffset>("SELECT updated_at FROM users")).Should().Be(createdAt);
    }

    [Fact]
    public async Task Save_pendingEmailEqualToEmail_isRejectedByCheckConstraint()
    {
        // Entity bunu zaten engeller; yine de V4 kısıtı veritabanında da korur (modeldeki HasCheckConstraint ile uyumlu)
        await using var db = await fixture.CreateDatabaseAsync();

        var act = () => db.ExecuteAsync("INSERT INTO users (first_name, email, pending_email) VALUES ('A', 'a@example.com', 'a@example.com')");

        (await act.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be("chk_users_pending_email_differs");
    }

    // ---------- deleteByDeletedAtBefore (@Modifying toplu DELETE) ----------

    [Fact]
    public async Task DeleteByDeletedAtBefore_deletesOnlyStrictlyOlderSoftDeletedUsers()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        var cutoff = DateTimeOffset.Parse("2026-12-11T03:00:00Z");
        await UserTestSupport.InsertUserAsync(db, "old@example.com", deletedAt: cutoff.AddSeconds(-1));
        await UserTestSupport.InsertUserAsync(db, "older@example.com", deletedAt: cutoff.AddDays(-100));
        await UserTestSupport.InsertUserAsync(db, "boundary@example.com", deletedAt: cutoff);   // '<' : tam sınır silinmez
        await UserTestSupport.InsertUserAsync(db, "recent@example.com", deletedAt: cutoff.AddSeconds(1));
        await UserTestSupport.InsertUserAsync(db, "active@example.com");                          // deleted_at NULL

        var deleted = await InScopeAsync(harness, (repo, _) => repo.DeleteByDeletedAtBeforeAsync(cutoff, default));

        deleted.Should().Be(2);
        (await db.StringsAsync("SELECT email FROM users ORDER BY email")).Should().Equal("active@example.com", "boundary@example.com", "recent@example.com");
    }

    [Fact]
    public async Task DeleteByDeletedAtBefore_acceptsNonUtcOffsetCutoff()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await UserTestSupport.InsertUserAsync(db, "old@example.com", deletedAt: DateTimeOffset.Parse("2026-12-11T02:00:00Z"));

        // 06:00+03:00 = 03:00Z: Npgsql timestamptz'e UTC dışı ofset yazmaz; repository UTC'ye çevirir
        var deleted = await InScopeAsync(harness, (repo, _) =>
            repo.DeleteByDeletedAtBeforeAsync(new DateTimeOffset(2026, 12, 11, 6, 0, 0, TimeSpan.FromHours(3)), default));

        deleted.Should().Be(1);
    }

    [Fact]
    public async Task DeleteByDeletedAtBefore_cascadesToIdentitiesAndVerificationTokens()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        var cutoff = DateTimeOffset.Parse("2026-12-11T03:00:00Z");
        var expired = await UserTestSupport.InsertUserAsync(db, "old@example.com", deletedAt: cutoff.AddDays(-1));
        var kept = await UserTestSupport.InsertUserAsync(db, "kept@example.com");
        foreach (var id in new[] { expired, kept })
        {
            await db.ExecuteAsync("INSERT INTO user_identities (user_id, provider, password_hash) VALUES (@u, 'LOCAL', 'hash')", ("u", id));
            await db.ExecuteAsync(
                "INSERT INTO email_verification_tokens (user_id, email, token_hash, expires_at) VALUES (@u, 'x@example.com', @h, now() + interval '1 day')",
                ("u", id), ("h", "hash" + id));
        }

        var deleted = await InScopeAsync(harness, (repo, _) => repo.DeleteByDeletedAtBeforeAsync(cutoff, default));

        // Tek SQL: bağlı satırları DB'deki ON DELETE CASCADE siler
        deleted.Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM user_identities WHERE user_id = @u", ("u", expired))).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens WHERE user_id = @u", ("u", expired))).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM user_identities WHERE user_id = @u", ("u", kept))).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens WHERE user_id = @u", ("u", kept))).Should().Be(1);
    }

    [Fact]
    public async Task DeleteByDeletedAtBefore_nothingToDelete_returnsZeroAndIsIdempotent()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await UserTestSupport.InsertUserAsync(db, "active@example.com");

        (await InScopeAsync(harness, (repo, _) => repo.DeleteByDeletedAtBeforeAsync(DateTimeOffset.Parse("2030-01-01T00:00:00Z"), default))).Should().Be(0);
        (await InScopeAsync(harness, (repo, _) => repo.DeleteByDeletedAtBeforeAsync(DateTimeOffset.Parse("2030-01-01T00:00:00Z"), default))).Should().Be(0);
    }
}
