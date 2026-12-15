using FinSight.Api.Startup;
using FinSight.IntegrationTests.Support;
using FinSight.SharedKernel.Migrations;
using Npgsql;

namespace FinSight.IntegrationTests.Migrations;

[Collection(DatabaseCollection.Name)]
public class FinancialIntegrityTests(PostgresTemplateFixture fixture)
{
    private const string Seed = """
        INSERT INTO users(first_name,email) VALUES ('A','a@example.com'), ('B','b@example.com');
        INSERT INTO categories(user_id,category_type,name)
        VALUES (NULL,'INCOME',' Shared '),(1,'EXPENSE','Food'),(2,'EXPENSE','Food');
        """;

    private const string Insert = "INSERT INTO transactions(user_id,category_id,amount,transaction_date) VALUES ";

    private static async Task RejectAsync(TestDatabase db, string sql, string state = PostgresErrorCodes.CheckViolation)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(sql));
        error.SqlState.Should().Be(state);
    }

    [Fact]
    public async Task Assignments_require_active_shared_or_owned_category()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed);
        await db.ExecuteAsync(Insert + "(1,1,10,current_date),(1,2,20,current_date)");
        await RejectAsync(db, Insert + "(1,3,1,current_date)");
        await RejectAsync(db, "UPDATE transactions SET category_id=3 WHERE category_id=1");
        await RejectAsync(db, "UPDATE transactions SET user_id=2 WHERE category_id=2");
        await db.ExecuteAsync("UPDATE categories SET is_active=false WHERE id=2");
        await RejectAsync(db, Insert + "(1,2,10,current_date)");
        await RejectAsync(db, "UPDATE transactions SET category_id=2 WHERE category_id=1");
        await db.ExecuteAsync("UPDATE transactions SET amount=25,description='old',category_id=2 WHERE category_id=2");
        (await db.ScalarAsync<bool>("SELECT updated_at>created_at AND description='old' AND amount=25 FROM transactions WHERE category_id=2")).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Assignment_locks_category_until_commit(bool previouslyUsed)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed);
        const string add = Insert + "(1,2,1,current_date)";
        if (previouslyUsed)
        {
            await db.ExecuteAsync(add);
        }

        await using var connection = await db.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(add, connection, transaction);
        await command.ExecuteNonQueryAsync();
        await RejectAsync(db, "SELECT id FROM categories WHERE id=2 FOR UPDATE NOWAIT", PostgresErrorCodes.LockNotAvailable);
        await transaction.CommitAsync();
        await db.ExecuteAsync("UPDATE categories SET is_active=false WHERE id=2");
        await RejectAsync(db, add);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("'NaN'")]
    public async Task Amount_must_be_positive_and_finite(string amount)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed);
        await RejectAsync(db, Insert + $"(1,1,{amount},current_date)");
    }

    [Fact]
    public async Task Usage_cannot_be_forged_or_cleared_even_after_last_transaction()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed);
        await RejectAsync(db, "INSERT INTO categories(category_type,name,has_been_used) VALUES ('INCOME','Fake',true)");
        await RejectAsync(db, "UPDATE categories SET has_been_used=true WHERE id=2");
        await RejectAsync(db, "INSERT INTO categories(user_id,category_type,name) VALUES (1,'EXPENSE',' fOOD ')", PostgresErrorCodes.UniqueViolation);
        await db.ExecuteAsync(Insert + "(1,2,1,current_date)");
        await RejectAsync(db, "DELETE FROM categories WHERE id=2", PostgresErrorCodes.ForeignKeyViolation);
        await db.ExecuteAsync("DELETE FROM transactions");
        await RejectAsync(db, "UPDATE categories SET has_been_used=false WHERE id=2");
        await RejectAsync(db, "UPDATE categories SET user_id=NULL WHERE id=2");
        await RejectAsync(db, "UPDATE categories SET category_type='INCOME' WHERE id=2");
    }

    [Fact]
    public async Task User_delete_preserves_shared_and_other_users_records()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed);
        await db.ExecuteAsync(Insert + "(1,1,1,current_date),(1,2,2,current_date),(2,3,3,current_date)");
        await db.ExecuteAsync("DELETE FROM users WHERE id=1");
        (await db.StringsAsync("SELECT id::text FROM categories ORDER BY id")).Should().Equal("1", "3");
        (await db.StringsAsync("SELECT user_id::text FROM transactions")).Should().Equal("2");
    }

    [Fact]
    public async Task Upgrade_rolls_back_conflicts_then_normalizes_and_backfills()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);
        var runner = new MigrationRunner(db.ConnectionString);
        await runner.MigrateAsync(scripts.Take(7).ToList());
        await db.ExecuteAsync(Seed);
        await db.ExecuteAsync(Insert + "(1,3,5,current_date)");
        await Assert.ThrowsAsync<MigrationException>(() => runner.MigrateAsync(scripts));
        await db.ExecuteAsync("UPDATE transactions SET category_id=1");
        await db.ExecuteAsync("INSERT INTO categories(category_type,name) VALUES ('INCOME','shared')");
        await Assert.ThrowsAsync<MigrationException>(() => runner.MigrateAsync(scripts));
        (await db.ScalarAsync<long>("SELECT count(*) FROM schema_migrations")).Should().Be(7);
        await db.ExecuteAsync("DELETE FROM categories WHERE name='shared'");
        (await runner.MigrateAsync(scripts)).Should().Be(new MigrationReport(1, 7));
        (await db.ScalarAsync<bool>("SELECT name='Shared' AND has_been_used FROM categories WHERE id=1")).Should().BeTrue();
    }
}
