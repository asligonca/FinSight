using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Support.Models;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Persistence;

[Collection(DatabaseCollection.Name)]
public class FinSightDbContextTests(PostgresTemplateFixture fixture)
{
    private static HashSet<string> EntityNames(TestHarness harness)
    {
        using var scope = harness.CreateScope();
        return scope.ServiceProvider.GetRequiredService<FinSightDbContext>().Model.GetEntityTypes().Select(e => e.ClrType.Name).ToHashSet();
    }

    [Fact]
    public async Task Model_withoutRegisteredAssemblies_isEmpty()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, modelNamespace: null);

        EntityNames(harness).Should().BeEmpty();
    }

    [Fact]
    public async Task Model_registeredAssembly_picksUpInternalEntityTypeConfigurations()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.Valid);

        EntityNames(harness).Should().BeEquivalentTo(nameof(TestUser), nameof(TestIdentity));
    }

    [Fact]
    public async Task Model_differentRegistrationsInSameProcess_doNotShareCachedModel()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var withUsers = TestHarness.Create(db, Variants.Valid);
        await using var withMissing = TestHarness.Create(db, Variants.MissingTable);
        await using var empty = TestHarness.Create(db, modelNamespace: null);

        EntityNames(withUsers).Should().HaveCount(2);
        EntityNames(withMissing).Should().Equal(nameof(TestUser));
        EntityNames(empty).Should().BeEmpty();
    }

    [Fact]
    public async Task AddEntityConfigurations_sameAssemblyTwice_isIdempotent()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, modelNamespace: null, configure: s =>
        {
            s.AddEntityConfigurations(typeof(TestUser).Assembly, Variants.Only(Variants.Valid));
        });

        EntityNames(harness).Should().HaveCount(2);
    }

    [Fact]
    public async Task Model_columnNamesAreExplicit_noSnakeCaseConventionMagic()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.Valid);
        await using var scope = harness.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();

        context.Set<TestUser>().Add(new TestUser { FirstName = "Ayşe", Email = "ayse@example.com", Phone = "+905551112233", Birthday = new DateOnly(1990, 3, 7) });
        await context.SaveChangesAsync();

        (await db.ScalarAsync<string>("SELECT first_name FROM users")).Should().Be("Ayşe");
        (await db.ScalarAsync<DateOnly>("SELECT birthday FROM users")).Should().Be(new DateOnly(1990, 3, 7));
        (await db.ScalarAsync<bool>("SELECT email_verified FROM users")).Should().BeFalse();
    }
}
