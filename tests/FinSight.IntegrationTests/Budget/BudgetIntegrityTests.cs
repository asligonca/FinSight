using FinSight.Api.Startup;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using FinSight.SharedKernel.Migrations;
using Npgsql;

namespace FinSight.IntegrationTests.Budget;

[Collection(DatabaseCollection.Name)]
public class BudgetIntegrityTests(PostgresTemplateFixture fixture)
{
    private const string Insert = "INSERT INTO budgets(user_id, category_id, month, amount) VALUES (1, 1, '2026-05-01', 100)";
    private const string ActiveRule = "trg_budgets_category_active";
    private const string Archive = "UPDATE categories SET archived_at=now() WHERE id=1";

    private static async Task SeedAsync(TestDatabase db)
    {
        await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await db.ExecuteAsync("""
            INSERT INTO categories(user_id, name, type, color, icon) VALUES
                (1,'Market','EXPENSE','#112233','cart'),
                (1,'Travel','EXPENSE','#112233','car'),
                (2,'Market','EXPENSE','#112233','cart'),
                (1,'Salary','INCOME','#112233','cash');
            """);
    }

    private static async Task RejectAsync(TestDatabase db, string sql, string constraint,
        string state = PostgresErrorCodes.CheckViolation)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(sql));
        error.SqlState.Should().Be(state);
        error.ConstraintName.Should().Be(constraint);
    }

    [Fact]
    public async Task NaN_is_rejected_on_insert_and_update()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await RejectAsync(db, "INSERT INTO budgets(user_id,category_id,month,amount) VALUES (1,1,'2026-05-01','NaN')", "chk_budgets_amount_finite");
        await db.ExecuteAsync(Insert);
        await RejectAsync(db, "UPDATE budgets SET amount='NaN'", "chk_budgets_amount_finite");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Category_must_be_an_expense_owned_by_the_budget_user(int category)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(
            "INSERT INTO budgets(user_id,category_id,month,amount) VALUES (1,@id,'2026-05-01',100)", ("id", category)));
        error.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
        error.ConstraintName.Should().Be("fk_budgets_category");
        await db.ExecuteAsync(Insert);
        await RejectAsync(db, "UPDATE budgets SET category_type='INCOME'", "chk_budgets_category_type");
    }

    [Fact]
    public async Task Archived_category_rejects_insert_and_reassignment()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Archive);
        await RejectAsync(db, Insert, ActiveRule);
        await db.ExecuteAsync("INSERT INTO budgets(user_id,category_id,month,amount) VALUES (1,2,'2026-05-01',100)");
        await RejectAsync(db, "UPDATE budgets SET category_id=1", ActiveRule);
        (await db.ScalarAsync<long>("SELECT category_id FROM budgets")).Should().Be(2);
    }

    [Theory]
    [InlineData("DELETE FROM users WHERE id=1")]
    [InlineData("DELETE FROM categories WHERE id=1")]
    public async Task Deletion_still_cascades(string delete)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Insert);
        await db.ExecuteAsync(Archive);
        await db.ExecuteAsync(delete);
        (await db.ScalarAsync<long>("SELECT count(*) FROM budgets")).Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Archive_and_assignment_are_serialized(bool archiveFirst)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await using var first = await db.OpenAsync();
        await using var second = await db.OpenAsync();
        await using var tx = await first.BeginTransactionAsync();
        await using var writer = new NpgsqlCommand(archiveFirst ? Archive : Insert, first, tx);
        await writer.ExecuteNonQueryAsync();
        await using var contender = new NpgsqlCommand(archiveFirst ? Insert : Archive, second);
        var pending = contender.ExecuteNonQueryAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var blocked = new NpgsqlCommand("SELECT @first = ANY(pg_blocking_pids(@second))", first, tx);
            blocked.Parameters.AddWithValue("first", first.ProcessID);
            blocked.Parameters.AddWithValue("second", second.ProcessID);
            while (await blocked.ExecuteScalarAsync(timeout.Token) is not true)
            {
                await Task.Delay(10, timeout.Token);
            }
        }
        finally
        {
            await tx.CommitAsync();
        }

        if (archiveFirst)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => pending);
            error.ConstraintName.Should().Be(ActiveRule);
        }
        else
        {
            (await pending).Should().Be(1);
        }
        (await db.ScalarAsync<long>("SELECT count(*) FROM budgets")).Should().Be(archiveFirst ? 0 : 1);
        (await db.ScalarAsync<bool>("SELECT archived_at IS NOT NULL FROM categories WHERE id=1")).Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Upgrade_is_atomic_and_preserves_archived_history(bool invalid)
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);
        var runner = new MigrationRunner(db.ConnectionString);
        await runner.MigrateAsync(scripts.Take(10).ToList());
        await SeedAsync(db);
        await db.ExecuteAsync(Insert);
        await db.ExecuteAsync(Archive);
        if (invalid)
        {
            await db.ExecuteAsync("UPDATE budgets SET amount='NaN'");
        }
        const string snapshot = "SELECT to_jsonb(b)::text FROM budgets b";
        var before = await db.ScalarAsync<string>(snapshot);
        var upgrade = scripts.Take(11).ToList();
        if (invalid)
        {
            var failure = await Assert.ThrowsAsync<MigrationException>(() => runner.MigrateAsync(upgrade));
            Assert.IsType<PostgresException>(failure.InnerException).ConstraintName.Should().Be("chk_budgets_amount_finite");
            (await db.ScalarAsync<long>("SELECT count(*) FROM schema_migrations")).Should().Be(10);
            (await db.ScalarAsync<bool>("SELECT to_regprocedure('public.budget_check_category_active()') IS NULL")).Should().BeTrue();
            (await db.ScalarAsync<long>("SELECT count(*) FROM pg_constraint WHERE conname='chk_budgets_amount_finite'")).Should().Be(0);
        }
        else
        {
            (await runner.MigrateAsync(upgrade)).Should().Be(new MigrationReport(1, 10));
            await RejectAsync(db, "INSERT INTO budgets(user_id,category_id,month,amount) VALUES (1,1,'2026-06-01',100)", ActiveRule);
        }
        (await db.ScalarAsync<string>(snapshot)).Should().Be(before);
    }

    [Fact]
    public async Task Archived_history_allows_amount_edits_but_not_a_new_month()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Insert);
        await db.ExecuteAsync(Archive);
        await db.ExecuteAsync("UPDATE budgets SET amount=125, category_id=category_id, month=month");
        await RejectAsync(db, "UPDATE budgets SET month='2026-06-01'", ActiveRule);
        (await db.ScalarAsync<decimal>("SELECT amount FROM budgets WHERE month='2026-05-01'")).Should().Be(125m);
        (await db.ExecuteAsync("UPDATE budgets SET category_id=2, month='2026-06-01'")).Should().Be(1);
    }
}
