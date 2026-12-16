using FinSight.Api.Startup;
using FinSight.IntegrationTests.Support;
using FinSight.SharedKernel.Migrations;
using Npgsql;

namespace FinSight.IntegrationTests.Migrations;

[Collection(DatabaseCollection.Name)]
public class TransactionImportIntegrityTests(PostgresTemplateFixture fixture)
{
    private const string Seed = """
        INSERT INTO users(first_name,email) VALUES ('A','a@example.com'), ('B','b@example.com');
        INSERT INTO categories(user_id,category_type,name)
        VALUES (NULL,'INCOME','Shared'),(1,'EXPENSE','Food'),(2,'EXPENSE','Food');
        """;
    private const string Headers = """
        INSERT INTO transaction_imports(user_id,file_name,row_count)
        VALUES (1,'a.csv',1),(2,'b.csv',1),(1,'second.csv',1);
        """;
    private const string Insert = """
        INSERT INTO transactions(user_id,category_id,amount,transaction_date,source,import_id,import_fingerprint)
        VALUES
        """;
    private const string Imported = Insert + " (1,1,10,current_date,'IMPORT',1,repeat('a',64))";
    private const string Duplicate = Insert + " (1,1,10,current_date,'IMPORT',3,repeat('a',64))";
    private const string Manual = """
        INSERT INTO transactions(user_id,category_id,amount,transaction_date) VALUES (1,1,1,current_date)
        """;

    private static async Task RejectAsync(TestDatabase db, string sql, string constraint, string state = PostgresErrorCodes.CheckViolation)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.ExecuteAsync(sql));
        error.SqlState.Should().Be(state);
        error.ConstraintName.Should().Be(constraint);
    }

    [Fact]
    public async Task Upgrade_from_eight_preserves_existing_data_and_usage()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);
        var runner = new MigrationRunner(db.ConnectionString);
        await runner.MigrateAsync(scripts.Take(8).ToList());
        await db.ExecuteAsync(Seed + Manual);
        (await runner.MigrateAsync(scripts)).Should().Be(new MigrationReport(2, 8));
        (await db.ScalarAsync<bool>("SELECT bool_and(updated_at=created_at AND color='#757575' AND icon='tag') FROM categories")).Should().BeTrue();
        (await db.ScalarAsync<bool>("SELECT has_been_used FROM categories WHERE id=1")).Should().BeTrue();
        (await db.ScalarAsync<bool>("SELECT source='MANUAL' AND import_id IS NULL AND import_fingerprint IS NULL AND amount=1 FROM transactions")).Should().BeTrue();
    }

    [Fact]
    public async Task Category_metadata_is_normalized_and_first_use_is_not_an_edit()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed);
        await db.ExecuteAsync("INSERT INTO categories(category_type,name,color) VALUES ('EXPENSE','New','#aB09ef')");
        (await db.ScalarAsync<string>("SELECT color FROM categories WHERE name='New'")).Should().Be("#AB09EF");
        await RejectAsync(db, "UPDATE categories SET color='#ABCDEZ'", "chk_categories_color");
        await RejectAsync(db, "UPDATE categories SET icon='   '", "chk_categories_icon_not_blank");
        await db.ExecuteAsync(Manual);
        (await db.ScalarAsync<bool>("SELECT updated_at=created_at AND has_been_used FROM categories WHERE id=1")).Should().BeTrue();
        await db.ExecuteAsync("UPDATE categories SET color='#abcdef',icon='cart' WHERE id=1");
        (await db.ScalarAsync<bool>("SELECT color='#ABCDEF' AND updated_at>created_at FROM categories WHERE id=1")).Should().BeTrue();
    }

    [Theory]
    [InlineData("'MANUAL',1,NULL", "chk_transactions_import_origin")]
    [InlineData("'MANUAL',NULL,repeat('a',64)", "chk_transactions_import_origin")]
    [InlineData("'IMPORT',NULL,repeat('a',64)", "chk_transactions_import_origin")]
    [InlineData("'IMPORT',1,NULL", "chk_transactions_import_origin")]
    [InlineData("'IMPORT',1,repeat('a',63)", "chk_transactions_import_fingerprint")]
    [InlineData("'IMPORT',1,repeat('g',64)", "chk_transactions_import_fingerprint")]
    [InlineData("'IMPORT',1,repeat('A',64)", "chk_transactions_import_fingerprint")]
    public async Task Invalid_source_combinations_fail(string values, string constraint)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed + Headers);
        await RejectAsync(db, Insert + " (1,1,10,current_date," + values + ")", constraint);
    }

    [Fact]
    public async Task Unknown_source_and_invalid_header_are_rejected()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed + Headers);
        await RejectAsync(db, "UPDATE transaction_imports SET file_name='  '", "chk_transaction_imports_file_name");
        await RejectAsync(db, "UPDATE transaction_imports SET row_count=0", "chk_transaction_imports_row_count");
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.ExecuteAsync(Insert + " (1,1,10,current_date,'OTHER',NULL,NULL)"));
        error.SqlState.Should().Be(PostgresErrorCodes.CheckViolation);
        await db.ExecuteAsync("UPDATE transaction_imports SET file_name='renamed.csv' WHERE id=1");
        (await db.ScalarAsync<bool>("SELECT updated_at>created_at FROM transaction_imports WHERE id=1")).Should().BeTrue();
    }

    [Fact]
    public async Task Owners_must_match_and_fingerprints_are_unique_per_user()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed + Headers);
        await RejectAsync(db, Insert + " (1,1,10,current_date,'IMPORT',2,repeat('a',64))",
            "fk_transactions_import", PostgresErrorCodes.ForeignKeyViolation);
        await db.ExecuteAsync(Imported);
        await RejectAsync(db, Duplicate, "uk_transactions_user_import_fingerprint", PostgresErrorCodes.UniqueViolation);
        await db.ExecuteAsync(Insert + " (2,1,10,current_date,'IMPORT',2,repeat('a',64))");
        await RejectAsync(db, "UPDATE transaction_imports SET user_id=2 WHERE id=1",
            "fk_transactions_import", PostgresErrorCodes.ForeignKeyViolation);
        await db.ExecuteAsync("DELETE FROM users WHERE id=1");
        (await db.StringsAsync("SELECT user_id::text FROM transactions")).Should().Equal("2");
        (await db.StringsAsync("SELECT user_id::text FROM transaction_imports")).Should().Equal("2");
    }

    [Fact]
    public async Task Editing_preserves_provenance_and_blocks_header_deletion()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed + Headers + Imported);
        await db.ExecuteAsync("UPDATE transactions SET description='edit',amount=20,category_id=2,transaction_date=current_date-1");
        await RejectAsync(db, "UPDATE transactions SET import_id=3", "immutable_transaction_origin");
        await RejectAsync(db, "UPDATE transactions SET import_fingerprint=repeat('b',64)", "immutable_transaction_origin");
        await RejectAsync(db, "UPDATE transactions SET source='MANUAL',import_id=NULL,import_fingerprint=NULL", "immutable_transaction_origin");
        await RejectAsync(db, "DELETE FROM transaction_imports WHERE id=1", "fk_transactions_import", PostgresErrorCodes.ForeignKeyViolation);
        (await db.ScalarAsync<bool>("SELECT amount=20 AND category_id=2 AND import_fingerprint=repeat('a',64) FROM transactions")).Should().BeTrue();
        await db.ExecuteAsync(Manual);
        await RejectAsync(db, "UPDATE transactions SET source='IMPORT',import_id=3,import_fingerprint=repeat('b',64) WHERE source='MANUAL'", "immutable_transaction_origin");
    }

    [Fact]
    public async Task Invalid_category_rolls_back_header_and_entire_batch()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed);
        await db.ExecuteAsync("UPDATE categories SET is_active=false WHERE id=2");
        await using var connection = await db.OpenAsync();
        await using var tx = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(Headers + Imported +
            ",(1,2,5,current_date,'IMPORT',1,repeat('b',64))", connection, tx);
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        error.SqlState.Should().Be(PostgresErrorCodes.CheckViolation);
        await tx.RollbackAsync();
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(0);
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(0);
        (await db.ScalarAsync<bool>("SELECT has_been_used FROM categories WHERE id=1")).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Concurrent_duplicate_waits_for_first_writer(bool commit)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await db.ExecuteAsync(Seed + Headers);
        await using var first = await db.OpenAsync();
        await using var second = await db.OpenAsync();
        await using var tx = await first.BeginTransactionAsync();
        await using var writer = new NpgsqlCommand(Imported, first, tx);
        await writer.ExecuteNonQueryAsync();
        await using var contender = new NpgsqlCommand(Duplicate, second);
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
            if (commit)
            {
                await tx.CommitAsync();
            }
            else
            {
                await tx.RollbackAsync();
            }
        }

        if (commit)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => pending);
            error.ConstraintName.Should().Be("uk_transactions_user_import_fingerprint");
        }
        else
        {
            (await pending).Should().Be(1);
        }
        (await db.StringsAsync("SELECT import_id::text FROM transactions")).Should().Equal(commit ? "1" : "3");
    }
}
