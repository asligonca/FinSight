using FinSight.Api.Startup;
using FinSight.IntegrationTests.Support;
using FinSight.IntegrationTests.Users;
using FinSight.SharedKernel.Migrations;
using Npgsql;

namespace FinSight.IntegrationTests.Finance;

[Collection(DatabaseCollection.Name)]
public class FinanceIntegrityTests(PostgresTemplateFixture fixture)
{
    private const string Manual = """
        INSERT INTO transactions(user_id, category_id, type, amount, occurred_on)
        VALUES (1, 1, 'EXPENSE', 10, DATE '2026-05-17')
        """;

    private const string Imported = """
        INSERT INTO transactions(user_id, category_id, type, amount, occurred_on, source, import_id, import_fingerprint)
        VALUES (1, 1, 'EXPENSE', 20, DATE '2026-05-17', 'IMPORT', 1, repeat('a',64))
        """;

    private const string Archive = "UPDATE categories SET archived_at=now() WHERE id=1";

    private static async Task SeedAsync(TestDatabase db)
    {
        await UserTestSupport.InsertUserAsync(db, "a@example.com");
        await UserTestSupport.InsertUserAsync(db, "b@example.com");
        await db.ExecuteAsync("""
            INSERT INTO categories(user_id, name, type, color, icon) VALUES
                (1,'Market','EXPENSE','#112233','cart'),
                (1,'Travel','EXPENSE','#112233','car'),
                (2,'Market','EXPENSE','#112233','cart');
            INSERT INTO transaction_imports(user_id, file_name, row_count)
            VALUES (1,'first.csv',1),(2,'other.csv',1),(1,'second.csv',1);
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
    public async Task Rejects_nan_but_preserves_positive_check()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Manual);
        await RejectAsync(db, "UPDATE transactions SET amount='NaN'", "chk_transactions_amount_finite");
        await RejectAsync(db, "UPDATE transactions SET amount=0", "chk_transactions_amount_positive");
    }

    [Fact]
    public async Task Cross_owner_import_is_rejected_and_undo_only_deletes_linked_rows()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await RejectAsync(db, """
            INSERT INTO transactions(user_id,category_id,type,amount,occurred_on,source,import_id,import_fingerprint)
            VALUES (1,1,'EXPENSE',5,current_date,'IMPORT',2,repeat('b',64))
            """, "fk_transactions_import", PostgresErrorCodes.ForeignKeyViolation);
        await db.ExecuteAsync(Imported);
        await db.ExecuteAsync(Manual);
        await db.ExecuteAsync("UPDATE transactions SET amount=21,category_id=2 WHERE source='IMPORT'");
        await db.ExecuteAsync("DELETE FROM transaction_imports WHERE id=1");
        (await db.StringsAsync("SELECT source FROM transactions")).Should().Equal("MANUAL");
        (await db.ScalarAsync<long>("SELECT count(*) FROM transaction_imports")).Should().Be(2);
    }

    [Fact]
    public async Task User_delete_cascades_only_for_its_owner()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Imported);
        await db.ExecuteAsync(Manual);
        await db.ExecuteAsync("DELETE FROM users WHERE id=1");
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(0);
        (await db.StringsAsync("SELECT user_id::text FROM transaction_imports")).Should().Equal("2");
        (await db.StringsAsync("SELECT user_id::text FROM categories")).Should().Equal("2");
    }

    [Fact]
    public async Task Archived_category_blocks_new_assignments_but_allows_history_edits()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Manual);
        await db.ExecuteAsync(Archive);
        await RejectAsync(db, Manual, "trg_transactions_category_active");
        await RejectAsync(db, Imported, "trg_transactions_category_active");
        await db.ExecuteAsync("UPDATE transactions SET category_id=category_id, amount=12, occurred_on=DATE '2026-05-18', description='Edit'");
        (await db.ScalarAsync<bool>("SELECT amount=12 AND occurred_on=DATE '2026-05-18' AND description='Edit' FROM transactions")).Should().BeTrue();
        await RejectAsync(db, "UPDATE transactions SET user_id=2", "fk_transactions_category", PostgresErrorCodes.ForeignKeyViolation);
        await RejectAsync(db, "UPDATE transactions SET type='INCOME'", "fk_transactions_category", PostgresErrorCodes.ForeignKeyViolation);
        await db.ExecuteAsync("UPDATE transactions SET category_id=2");
        await RejectAsync(db, "UPDATE transactions SET category_id=1", "trg_transactions_category_active");
        await RejectAsync(db, "UPDATE transactions SET category_id=999", "fk_transactions_category", PostgresErrorCodes.ForeignKeyViolation);
    }

    [Theory]
    [InlineData("source='MANUAL'")]
    [InlineData("import_id=3")]
    [InlineData("import_fingerprint=repeat('b',64)")]
    [InlineData("import_fingerprint=NULL")]
    public async Task Origin_is_immutable(string assignment)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Imported);
        await RejectAsync(db, "UPDATE transactions SET " + assignment, "trg_transactions_origin_immutable");
        (await db.ExecuteAsync("UPDATE transactions SET import_id=import_id,description='Edited'")).Should().Be(1);
    }

    [Fact]
    public async Task Manual_row_cannot_be_reclassified_as_imported()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync(Manual);
        await RejectAsync(db, "UPDATE transactions SET source='IMPORT',import_id=1,import_fingerprint=repeat('a',64)",
            "trg_transactions_origin_immutable");
    }

    [Fact]
    public async Task Rejects_untrimmed_category_and_blank_file_name()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await RejectAsync(db, "UPDATE categories SET name=' New' WHERE id=1", "chk_categories_name_trimmed");
        await RejectAsync(db, "UPDATE categories SET name='New ' WHERE id=1", "chk_categories_name_trimmed");
        await RejectAsync(db, "UPDATE transaction_imports SET file_name='   '", "chk_transaction_imports_file_name_not_blank");
    }

    [Theory]
    [InlineData("İstanbul", "istanbul")]
    [InlineData("MIGROS", "Migros")]
    public async Task Active_names_are_unique_per_user_and_type(string name, string duplicate)
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await SeedAsync(db);
        await db.ExecuteAsync("UPDATE categories SET name=@name WHERE id=1", ("name", name));
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            db.ExecuteAsync("UPDATE categories SET name=@name WHERE id=2", ("name", duplicate)));
        error.ConstraintName.Should().Be("uk_categories_user_type_name");
        await db.ExecuteAsync(Archive);
        (await db.ExecuteAsync("UPDATE categories SET name=@name WHERE id=2", ("name", duplicate))).Should().Be(1);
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
        await using var writer = new NpgsqlCommand(archiveFirst ? Archive : Manual, first, tx);
        await writer.ExecuteNonQueryAsync();
        await using var contender = new NpgsqlCommand(archiveFirst ? Manual : Archive, second);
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
            error.ConstraintName.Should().Be("trg_transactions_category_active");
        }
        else
        {
            (await pending).Should().Be(1);
        }
        (await db.ScalarAsync<long>("SELECT count(*) FROM transactions")).Should().Be(archiveFirst ? 0 : 1);
        (await db.ScalarAsync<bool>("SELECT archived_at IS NOT NULL FROM categories WHERE id=1")).Should().BeTrue();
    }

    private static async Task<List<string>> SnapshotAsync(TestDatabase db)
        => await db.StringsAsync("""
            SELECT to_jsonb(c)::text FROM categories c
            UNION ALL SELECT to_jsonb(t)::text FROM transactions t
            UNION ALL SELECT to_jsonb(i)::text FROM transaction_imports i
            ORDER BY 1
            """);

    [Fact]
    public async Task Upgrade_preserves_existing_data_including_archived_history()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);
        var runner = new MigrationRunner(db.ConnectionString);
        await runner.MigrateAsync(scripts.Take(8).ToList());
        await SeedAsync(db);
        await db.ExecuteAsync(Manual);
        await db.ExecuteAsync(Imported);
        await db.ExecuteAsync(Archive);
        var before = await SnapshotAsync(db);
        (await runner.MigrateAsync(scripts.Take(9).ToList())).Should().Be(new MigrationReport(1, 8));
        (await SnapshotAsync(db)).Should().Equal(before);
    }

    [Theory]
    [InlineData("UPDATE transactions SET amount='NaN'", "chk_transactions_amount_finite")]
    [InlineData("UPDATE transactions SET import_id=2", "fk_transactions_import")]
    [InlineData("UPDATE categories SET name=' Food' WHERE id=1", "chk_categories_name_trimmed")]
    [InlineData("UPDATE transaction_imports SET file_name='  '", "chk_transaction_imports_file_name_not_blank")]
    public async Task Invalid_legacy_data_rolls_back_schema_and_history(string invalid, string constraint)
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);
        var runner = new MigrationRunner(db.ConnectionString);
        await runner.MigrateAsync(scripts.Take(8).ToList());
        await SeedAsync(db);
        await db.ExecuteAsync(Imported);
        await db.ExecuteAsync(invalid);
        var before = await SnapshotAsync(db);
        var failure = await Assert.ThrowsAsync<MigrationException>(() => runner.MigrateAsync(scripts));
        Assert.IsType<PostgresException>(failure.InnerException).ConstraintName.Should().Be(constraint);
        (await SnapshotAsync(db)).Should().Equal(before);
        (await db.ScalarAsync<long>("SELECT count(*) FROM schema_migrations")).Should().Be(8);
        (await db.ScalarAsync<long>("SELECT count(*) FROM pg_constraint WHERE conname IN ('chk_transactions_amount_finite','uk_transaction_imports_id_user')")).Should().Be(0);
        (await db.ScalarAsync<string>("SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname='fk_transactions_import'"))
            .Should().Be("FOREIGN KEY (import_id) REFERENCES transaction_imports(id) ON DELETE CASCADE");
    }
}
