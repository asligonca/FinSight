using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Support.Models;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Persistence;

// Java ddl-auto=validate karşılığı. Model boşken de çalışmalı; modül entity'leri gelince kapsam kendiliğinden genişler.
[Collection(DatabaseCollection.Name)]
public class SchemaValidatorTests(PostgresTemplateFixture fixture)
{
    private static async Task<IReadOnlyList<string>> ProblemsAsync(TestHarness harness)
    {
        await using var scope = harness.CreateScope();
        return await SchemaValidator.FindProblemsAsync(scope.ServiceProvider.GetRequiredService<FinSightDbContext>());
    }

    [Fact]
    public async Task EmptyModel_againstMigratedDatabase_passes()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, modelNamespace: null);

        (await ProblemsAsync(harness)).Should().BeEmpty();
    }

    [Fact]
    public async Task EmptyModel_againstEmptyDatabase_passes()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var harness = TestHarness.Create(db, modelNamespace: null);

        (await ProblemsAsync(harness)).Should().BeEmpty();
    }

    [Fact]
    public async Task ValidateAsync_emptyModel_doesNotThrow()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, modelNamespace: null);
        await using var scope = harness.CreateScope();

        var act = async () => await SchemaValidator.ValidateAsync(scope.ServiceProvider.GetRequiredService<FinSightDbContext>());

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task MatchingModel_againstMigratedDatabase_passes()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.Valid);

        (await ProblemsAsync(harness)).Should().BeEmpty();
    }

    [Fact]
    public async Task MatchingModel_againstEmptyDatabase_reportsMissingTables()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.Valid);

        var problems = await ProblemsAsync(harness);

        problems.Should().Contain("Missing table: public.user_identities").And.Contain("Missing table: public.users");
    }

    [Fact]
    public async Task ModelTable_notInDatabase_isReported()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.MissingTable);

        (await ProblemsAsync(harness)).Should().Equal("Missing table: public.users_that_do_not_exist");
    }

    [Fact]
    public async Task ModelColumn_notInDatabase_isReported()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.MissingColumn);

        (await ProblemsAsync(harness)).Should().Equal("Schema-validation: missing column [last_name_missing] in table [users]");
    }

    [Fact]
    public async Task ColumnTypeMismatch_isReported()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.WrongType);

        var problems = await ProblemsAsync(harness);

        problems.Should().ContainSingle().Which.Should().Contain("wrong column type").And.Contain("[first_name]").And.Contain("found [character varying]").And.Contain("expecting [text]");
    }

    [Fact]
    public async Task ColumnLengthMismatch_isReported()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.WrongLength);

        var problems = await ProblemsAsync(harness);

        problems.Should().ContainSingle().Which.Should().Contain("wrong column length").And.Contain("[first_name]").And.Contain("found [100]").And.Contain("expecting [50]");
    }

    [Fact]
    public async Task NullabilityMismatch_isReported()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.WrongNullability);

        var problems = await ProblemsAsync(harness);

        problems.Should().ContainSingle().Which.Should().Contain("wrong nullability").And.Contain("[last_name]").And.Contain("found [NULL]").And.Contain("expecting [NOT NULL]");
    }

    [Fact]
    public async Task IdentityMismatch_isReported()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.WrongIdentity);

        var problems = await ProblemsAsync(harness);

        problems.Should().ContainSingle().Which.Should().Contain("wrong identity generation").And.Contain("found [ALWAYS]").And.Contain("expecting [BY DEFAULT]");
    }

    [Fact]
    public async Task ExtraDatabaseColumnsAndTables_areNotErrors()
    {
        // Hibernate validate de DB'deki fazlalığa karışmaz: users'ın modelde olmayan pending_email kolonu ve tüm diğer tablolar
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync("ALTER TABLE users ADD COLUMN extra_note TEXT");
        await using var harness = TestHarness.Create(db, Variants.Valid);

        (await ProblemsAsync(harness)).Should().BeEmpty();
    }

    [Fact]
    public async Task ValidateAsync_withProblems_throwsAggregatedException()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = TestHarness.Create(db, Variants.MissingColumn);
        await using var scope = harness.CreateScope();

        var act = async () => await SchemaValidator.ValidateAsync(scope.ServiceProvider.GetRequiredService<FinSightDbContext>());

        var ex = (await act.Should().ThrowAsync<SchemaValidationException>()).Which;
        ex.Problems.Should().ContainSingle();
        ex.Message.Should().StartWith("Schema-validation failed").And.Contain("last_name_missing");
    }
}
