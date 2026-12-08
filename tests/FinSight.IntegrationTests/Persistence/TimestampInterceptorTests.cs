using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Support.Models;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Persistence;

// Java: @CreationTimestamp created_at (updatable=false), @UpdateTimestamp updated_at (yalnızca users). Zaman kaynağı TimeProvider.
[Collection(DatabaseCollection.Name)]
public class TimestampInterceptorTests(PostgresTemplateFixture fixture)
{
    private static TestUser NewUser(string email = "a@example.com") => new() { FirstName = "Ayşe", Email = email };

    [Fact]
    public async Task Insert_setsCreatedAtAndUpdatedAtFromTimeProvider()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db);
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
        var user = NewUser();

        context.Set<TestUser>().Add(user);
        await context.SaveChangesAsync();

        user.CreatedAt.Should().Be(harness.Clock.GetUtcNow());
        user.UpdatedAt.Should().Be(harness.Clock.GetUtcNow());
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM users")).Should().Be(harness.Clock.GetUtcNow());
        (await db.ScalarAsync<DateTimeOffset>("SELECT updated_at FROM users")).Should().Be(harness.Clock.GetUtcNow());
    }

    [Fact]
    public async Task Insert_overwritesCallerSuppliedTimestamps()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db);
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
        var user = NewUser();
        user.CreatedAt = new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero);
        user.UpdatedAt = new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero);

        context.Set<TestUser>().Add(user);
        await context.SaveChangesAsync();

        user.CreatedAt.Should().Be(harness.Clock.GetUtcNow());
    }

    [Fact]
    public async Task Update_changesUpdatedAtButNeverCreatedAt()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db);
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
        var user = NewUser();
        context.Set<TestUser>().Add(user);
        await context.SaveChangesAsync();
        var createdAt = harness.Clock.GetUtcNow();

        harness.Clock.Advance(TimeSpan.FromMinutes(7));
        user.FirstName = "Fatma";
        user.CreatedAt = createdAt.AddYears(-5);   // updatable=false: yazılmamalı
        await context.SaveChangesAsync();

        var updatedAt = harness.Clock.GetUtcNow();
        updatedAt.Should().BeAfter(createdAt);
        user.UpdatedAt.Should().Be(updatedAt);
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM users")).Should().Be(createdAt);
        (await db.ScalarAsync<DateTimeOffset>("SELECT updated_at FROM users")).Should().Be(updatedAt);
        (await db.ScalarAsync<string>("SELECT first_name FROM users")).Should().Be("Fatma");
    }

    [Fact]
    public async Task SaveChanges_withoutChanges_doesNotTouchUpdatedAt()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db);
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
        var user = NewUser();
        context.Set<TestUser>().Add(user);
        await context.SaveChangesAsync();
        var firstWrite = harness.Clock.GetUtcNow();

        harness.Clock.Advance(TimeSpan.FromHours(1));
        var sameValue = user.FirstName;
        user.FirstName = sameValue;   // değer aynı: dirty değil (Hibernate gibi)
        await context.SaveChangesAsync();

        (await db.ScalarAsync<DateTimeOffset>("SELECT updated_at FROM users")).Should().Be(firstWrite);
    }

    [Fact]
    public async Task Update_afterReloadInNewContext_stillBumpsUpdatedAt()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db);
        await using (var scope = harness.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
            context.Set<TestUser>().Add(NewUser());
            await context.SaveChangesAsync();
        }

        harness.Clock.Advance(TimeSpan.FromDays(1));
        await using (var scope = harness.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
            var loaded = await context.Set<TestUser>().SingleAsync();
            loaded.EmailVerified = true;
            await context.SaveChangesAsync();
        }

        (await db.ScalarAsync<DateTimeOffset>("SELECT updated_at FROM users")).Should().Be(harness.Clock.GetUtcNow());
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM users")).Should().Be(harness.Clock.GetUtcNow().AddDays(-1));
    }

    [Fact]
    public async Task EntityWithoutUpdatedAtColumn_getsOnlyCreatedAt()
    {
        // user_identities / refresh_tokens / email_verification_tokens: Java'da yalnızca @CreationTimestamp
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db);
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
        var user = NewUser();
        context.Set<TestUser>().Add(user);
        await context.SaveChangesAsync();
        var identity = new TestIdentity { UserId = user.Id, Provider = "LOCAL", PasswordHash = "hash" };

        context.Set<TestIdentity>().Add(identity);
        await context.SaveChangesAsync();
        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        identity.LastLoginAt = harness.Clock.GetUtcNow();
        await context.SaveChangesAsync();

        identity.CreatedAt.Should().Be(new DateTimeOffset(2026, 1, 2, 3, 4, 5, 678, TimeSpan.Zero));
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM user_identities")).Should().Be(identity.CreatedAt);
        (await db.ScalarAsync<DateTimeOffset>("SELECT last_login_at FROM user_identities")).Should().Be(harness.Clock.GetUtcNow());
    }

    [Fact]
    public async Task Timestamps_areStoredAsUtcInstants()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, now: new DateTimeOffset(2030, 6, 15, 12, 0, 0, TimeSpan.FromHours(3)));
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();

        context.Set<TestUser>().Add(NewUser());
        await context.SaveChangesAsync();

        (await db.ScalarAsync<DateTime>("SELECT (created_at AT TIME ZONE 'UTC') FROM users")).Should().Be(new DateTime(2030, 6, 15, 9, 0, 0, DateTimeKind.Unspecified));
    }
}
