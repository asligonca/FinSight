using FinSight.Api.Startup;
using FinSight.IntegrationTests.Support;
using FinSight.SharedKernel.Migrations;

namespace FinSight.IntegrationTests.Migrations;

[Collection(DatabaseCollection.Name)]
public class MigrationRunnerTests(PostgresTemplateFixture fixture)
{
    private static IReadOnlyList<MigrationScript> EmbeddedScripts() => MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);

    private static MigrationRunner RunnerFor(TestDatabase db) => new(db.ConnectionString);

    private sealed record HistoryRow(int Rank, string? Version, string Description, string Type, string Script, int? Checksum, string InstalledBy, int ExecutionTime, bool Success);

    private static async Task<List<HistoryRow>> HistoryAsync(TestDatabase db)
    {
        var rows = new List<HistoryRow>();
        await using var connection = await db.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT installed_rank, version, description, type, script, checksum, installed_by, execution_time, success FROM schema_migrations ORDER BY installed_rank",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add(new HistoryRow(
                reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetInt32(5), reader.GetString(6), reader.GetInt32(7), reader.GetBoolean(8)));
        }
        return rows;
    }

    [Fact]
    public async Task Migrate_emptyDatabase_appliesAllTwelveMigrationsAndRecordsHistory()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        var report = await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        report.Should().Be(new MigrationReport(12, 0));
        var history = await HistoryAsync(db);
        history.Select(h => h.Rank).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12);
        history.Select(h => h.Version).Should().Equal("1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12");
        history.Select(h => h.Description).Should().Equal(
            "create users", "create user identities", "create email verification tokens", "add pending email to users", "create refresh tokens",
            "create categories", "create transactions", "add transaction imports", "add finance integrity", "create budgets", "add budget integrity", "create cards");
        history.Select(h => h.Script).Should().Equal(
            "0001_create_users.sql", "0002_create_user_identities.sql", "0003_create_email_verification_tokens.sql",
            "0004_add_pending_email_to_users.sql", "0005_create_refresh_tokens.sql",
            "0006_create_categories.sql", "0007_create_transactions.sql", "0008_add_transaction_imports.sql",
            "0009_add_finance_integrity.sql", "0010_create_budgets.sql",
            "0011_add_budget_integrity.sql", "0012_create_cards.sql");
        history.Select(h => h.Checksum).Should().Equal(1446329963, -758880030, 468865465, 223044794, 678366803, -1803203720, -112111067, 119979310, -1028050283, 2061780008, -1224970239, 562587321);
        history.Should().OnlyContain(h => h.Type == "SQL" && h.Success && h.InstalledBy == "postgres" && h.ExecutionTime >= 0);
    }

    [Fact]
    public async Task Migrate_emptyDatabase_createsExpectedTables()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        var tables = await db.StringsAsync("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY 1");
        tables.Should().Equal("budgets", "cards", "categories", "email_verification_tokens", "refresh_tokens", "schema_migrations", "transaction_imports", "transactions", "user_identities", "users");
    }

    [Fact]
    public async Task Migrate_emptyDatabase_createsConstraintsAndIndexesWithExpectedNames()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        var constraints = await db.StringsAsync(
            "SELECT conname FROM pg_constraint c JOIN pg_namespace n ON n.oid = c.connamespace WHERE n.nspname = 'public' AND c.contype IN ('p','u','f','c') AND conrelid::regclass::text <> 'schema_migrations' ORDER BY 1");
        constraints.Should().Equal(
            "chk_budgets_amount_finite",
            "chk_budgets_amount_positive",
            "chk_budgets_category_type",
            "chk_budgets_month_first_day",
            "chk_cards_available_limit_finite",
            "chk_cards_available_limit_range",
            "chk_cards_balance_finite",
            "chk_cards_balance_non_negative",
            "chk_cards_bank_name_trimmed",
            "chk_cards_color",
            "chk_cards_credit_limit_finite",
            "chk_cards_credit_limit_positive",
            "chk_cards_last_four",
            "chk_cards_name_trimmed",
            "chk_cards_type",
            "chk_cards_type_amounts",
            "chk_categories_color",
            "chk_categories_name_not_blank",
            "chk_categories_name_trimmed",
            "chk_categories_type",
            "chk_email_verification_tokens_expires",
            "chk_refresh_tokens_expires",
            "chk_transaction_imports_file_name_not_blank",
            "chk_transaction_imports_row_count",
            "chk_transactions_amount_finite",
            "chk_transactions_amount_positive",
            "chk_transactions_import_origin",
            "chk_transactions_source",
            "chk_transactions_type",
            "chk_user_identities_external_puid",
            "chk_user_identities_local_password",
            "chk_user_identities_provider",
            "chk_users_pending_email_differs",
            "fk_budgets_category",
            "fk_budgets_user",
            "fk_cards_user",
            "fk_categories_user",
            "fk_email_verification_tokens_user",
            "fk_refresh_tokens_user",
            "fk_transaction_imports_user",
            "fk_transactions_card",
            "fk_transactions_category",
            "fk_transactions_import",
            "fk_transactions_user",
            "fk_user_identities_user",
            "pk_budgets",
            "pk_cards",
            "pk_categories",
            "pk_email_verification_tokens",
            "pk_refresh_tokens",
            "pk_transaction_imports",
            "pk_transactions",
            "pk_user_identities",
            "pk_users",
            "uk_budgets_user_month_category",
            "uk_cards_id_user",
            "uk_categories_id_user_type",
            "uk_email_verification_tokens_token_hash",
            "uk_refresh_tokens_token_hash",
            "uk_transaction_imports_id_user",
            "uk_user_identities_provider_puid",
            "uk_user_identities_user_provider",
            "uk_users_email",
            "uk_users_phone");

        var indexes = await db.StringsAsync("SELECT indexname FROM pg_indexes WHERE schemaname = 'public' AND tablename <> 'schema_migrations' ORDER BY 1");
        indexes.Should().Equal(
            "idx_budgets_category_id",
            "idx_refresh_tokens_family_id",
            "idx_refresh_tokens_user_id",
            "idx_transaction_imports_user_id",
            "idx_transactions_import_id",
            "idx_transactions_user_card_occurred_on",
            "idx_transactions_user_category",
            "idx_transactions_user_occurred_on",
            "pk_budgets",
            "pk_cards",
            "pk_categories",
            "pk_email_verification_tokens",
            "pk_refresh_tokens",
            "pk_transaction_imports",
            "pk_transactions",
            "pk_user_identities",
            "pk_users",
            "uk_budgets_user_month_category",
            "uk_cards_id_user",
            "uk_cards_user_name",
            "uk_categories_id_user_type",
            "uk_categories_user_type_name",
            "uk_email_verification_tokens_token_hash",
            "uk_email_verification_tokens_user_active",
            "uk_refresh_tokens_token_hash",
            "uk_transaction_imports_id_user",
            "uk_transactions_user_import_fingerprint",
            "uk_user_identities_provider_puid",
            "uk_user_identities_user_provider",
            "uk_users_email",
            "uk_users_phone");
        (await db.ScalarAsync<string>("SELECT indexdef FROM pg_indexes WHERE indexname = 'uk_email_verification_tokens_user_active'"))
            .Should().Be("CREATE UNIQUE INDEX uk_email_verification_tokens_user_active ON public.email_verification_tokens USING btree (user_id) WHERE (used_at IS NULL)");
    }

    [Fact]
    public async Task Migrate_emptyDatabase_usersTableHasExpectedColumnsTypesAndDefaults()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        var columns = await db.StringsAsync(
            "SELECT column_name || ':' || data_type || ':' || coalesce(character_maximum_length::text, '-') || ':' || is_nullable || ':' || coalesce(identity_generation, '-') || ':' || coalesce(column_default, '-') " +
            "FROM information_schema.columns WHERE table_name = 'users' ORDER BY ordinal_position");
        columns.Should().Equal(
            "id:bigint:-:NO:ALWAYS:-",
            "first_name:character varying:100:NO:-:-",
            "last_name:character varying:100:YES:-:-",
            "email:character varying:255:NO:-:-",
            "phone:character varying:20:YES:-:-",
            "birthday:date:-:YES:-:-",
            "email_verified:boolean:-:NO:-:false",
            "deleted_at:timestamp with time zone:-:YES:-:-",
            "created_at:timestamp with time zone:-:NO:-:now()",
            "updated_at:timestamp with time zone:-:NO:-:now()",
            "pending_email:character varying:255:YES:-:-");
    }

    [Fact]
    public async Task Migrate_createsHistoryTable()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        var columns = await db.StringsAsync(
            "SELECT column_name || ':' || data_type || ':' || coalesce(character_maximum_length::text, '-') || ':' || is_nullable || ':' || coalesce(column_default, '-') " +
            "FROM information_schema.columns WHERE table_name = 'schema_migrations' ORDER BY ordinal_position");
        columns.Should().Equal(
            "installed_rank:integer:-:NO:-",
            "version:character varying:50:YES:-",
            "description:character varying:200:NO:-",
            "type:character varying:20:NO:-",
            "script:character varying:1000:NO:-",
            "checksum:integer:-:YES:-",
            "installed_by:character varying:100:NO:-",
            "installed_on:timestamp without time zone:-:NO:now()",
            "execution_time:integer:-:NO:-",
            "success:boolean:-:NO:-");
        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'schema_migrations'::regclass")).Should().Equal("schema_migrations_pk");
        (await db.StringsAsync("SELECT indexdef FROM pg_indexes WHERE tablename = 'schema_migrations' AND indexname = 'schema_migrations_success_idx'"))
            .Should().Equal("CREATE INDEX schema_migrations_success_idx ON public.schema_migrations USING btree (success)");
    }

    [Fact]
    public async Task Migrate_checkConstraints_areEnforced()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());
        await db.ExecuteAsync("INSERT INTO users (first_name, email) VALUES ('A', 'a@example.com')");

        var duplicate = async () => await db.ExecuteAsync("INSERT INTO users (first_name, email) VALUES ('B', 'a@example.com')");
        var badProvider = async () => await db.ExecuteAsync("INSERT INTO user_identities (user_id, provider, provider_user_id, password_hash) VALUES (1, 'FACEBOOK', 'fb-1', 'x')");
        var localWithoutPassword = async () => await db.ExecuteAsync("INSERT INTO user_identities (user_id, provider) VALUES (1, 'LOCAL')");
        var pendingSameAsEmail = async () => await db.ExecuteAsync("UPDATE users SET pending_email = email");

        (await duplicate.Should().ThrowAsync<Npgsql.PostgresException>()).Which.ConstraintName.Should().Be("uk_users_email");
        (await badProvider.Should().ThrowAsync<Npgsql.PostgresException>()).Which.ConstraintName.Should().Be("chk_user_identities_provider");
        (await localWithoutPassword.Should().ThrowAsync<Npgsql.PostgresException>()).Which.ConstraintName.Should().Be("chk_user_identities_local_password");
        (await pendingSameAsEmail.Should().ThrowAsync<Npgsql.PostgresException>()).Which.ConstraintName.Should().Be("chk_users_pending_email_differs");
    }

    [Fact]
    public async Task Migrate_secondRun_isNoOp()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());
        var before = await HistoryAsync(db);

        var report = await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        report.Should().Be(new MigrationReport(0, 12));
        (await HistoryAsync(db)).Should().BeEquivalentTo(before, o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task Migrate_templateDatabase_isAlreadyMigrated()
    {
        await using var db = await fixture.CreateDatabaseAsync();

        var report = await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        report.Should().Be(new MigrationReport(0, 12));
    }

    [Fact]
    public async Task Migrate_newerMigrationAdded_appliesOnlyThePendingOne()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());
        var scripts = EmbeddedScripts().Append(MigrationScript.Create("0013_add_note.sql", "ALTER TABLE users ADD COLUMN note TEXT;")).ToList();

        var report = await RunnerFor(db).MigrateAsync(scripts);

        report.Should().Be(new MigrationReport(1, 12));
        (await HistoryAsync(db)).Last().Should().Match<HistoryRow>(h => h.Rank == 13 && h.Version == "13" && h.Description == "add note");
        (await db.ScalarAsync<string>("SELECT column_name FROM information_schema.columns WHERE table_name = 'users' AND column_name = 'note'")).Should().Be("note");
    }

    [Fact]
    public async Task Migrate_lineEndingChange_doesNotBreakChecksumValidation()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());
        var crlf = EmbeddedScripts().Select(s => MigrationScript.Create(s.Script, s.Sql.Replace("\n", "\r\n"))).ToList();

        var act = async () => await RunnerFor(db).MigrateAsync(crlf);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Migrate_alreadyMigratedDatabase_isNotReapplied()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        foreach (var script in EmbeddedScripts())
        {
            await db.ExecuteAsync(script.Sql);
        }
        await RunnerFor(db).MigrateAsync([]);
        var rank = 0;
        foreach (var script in EmbeddedScripts())
        {
            await db.ExecuteAsync(
                "INSERT INTO schema_migrations (installed_rank, version, description, type, script, checksum, installed_by, execution_time, success) VALUES (@r, @v, @d, 'SQL', @s, @c, 'postgres', 5, TRUE)",
                ("r", ++rank), ("v", script.Version), ("d", script.Description), ("s", script.Script), ("c", script.Checksum));
        }

        var report = await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        report.Should().Be(new MigrationReport(0, 12));
    }

    [Fact]
    public async Task Migrate_checksumChangedInDatabase_failsWithMismatch()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());
        await db.ExecuteAsync("UPDATE schema_migrations SET checksum = checksum + 1 WHERE version = '2'");

        var act = async () => await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("checksum mismatch").And.Contain("0002_create_user_identities.sql");
    }

    [Fact]
    public async Task Migrate_scriptContentChanged_failsWithMismatchAndAppliesNothingMore()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());
        var tampered = EmbeddedScripts().Select(s => s.Version == "1" ? MigrationScript.Create(s.Script, s.Sql + "\n-- edited") : s)
            .Append(MigrationScript.Create("0013_extra.sql", "CREATE TABLE should_not_exist (id INT);")).ToList();

        var act = async () => await RunnerFor(db).MigrateAsync(tampered);

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("checksum mismatch");
        (await db.ScalarAsync<string>("SELECT to_regclass('should_not_exist')::text")).Should().BeNull();
        (await HistoryAsync(db)).Should().HaveCount(12);
    }

    [Fact]
    public async Task Migrate_descriptionChanged_fails()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());
        await db.ExecuteAsync("UPDATE schema_migrations SET description = 'something else' WHERE version = '3'");

        var act = async () => await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("description mismatch");
    }

    [Fact]
    public async Task Migrate_appliedMigrationMissingLocally_fails()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        var act = async () => await RunnerFor(db).MigrateAsync(EmbeddedScripts().Where(s => s.Version != "5").ToList());

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("not resolved locally");
    }

    [Fact]
    public async Task Migrate_outOfOrderPendingMigration_fails()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var all = EmbeddedScripts();
        await RunnerFor(db).MigrateAsync(all.Where(s => s.Version is "1" or "3").ToList());

        var act = async () => await RunnerFor(db).MigrateAsync(all);

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("out-of-order");
        (await HistoryAsync(db)).Should().HaveCount(2);
    }

    [Fact]
    public async Task Migrate_previousFailedHistoryRow_stopsTheRun()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(EmbeddedScripts());
        await db.ExecuteAsync("UPDATE schema_migrations SET success = FALSE WHERE version = '5'");

        var act = async () => await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("failed migration");
    }

    [Fact]
    public async Task Migrate_failingScript_rollsBackItsOwnTransactionOnly()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var broken = EmbeddedScripts().Take(2).Append(MigrationScript.Create(
            "0003_broken.sql", "CREATE TABLE half_done (id INT);\nINSERT INTO table_that_does_not_exist VALUES (1);")).ToList();

        var act = async () => await RunnerFor(db).MigrateAsync(broken);

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("0003_broken.sql");
        (await HistoryAsync(db)).Select(h => h.Version).Should().Equal("1", "2");
        (await db.ScalarAsync<string>("SELECT to_regclass('half_done')::text")).Should().BeNull();
        (await db.ScalarAsync<string>("SELECT to_regclass('user_identities')::text")).Should().Be("user_identities");
    }

    [Fact]
    public async Task Migrate_failedRun_canBeRetriedAfterFixing()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var broken = EmbeddedScripts().Take(1).Append(MigrationScript.Create("0002_x.sql", "SELECT * FROM nope;")).ToList();
        var act = async () => await RunnerFor(db).MigrateAsync(broken);
        await act.Should().ThrowAsync<MigrationException>();

        var report = await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        report.Should().Be(new MigrationReport(11, 1));
    }

    [Fact]
    public async Task Migrate_concurrentRunners_applyEachMigrationExactlyOnce()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        var reports = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RunnerFor(db).MigrateAsync(EmbeddedScripts())));

        reports.Sum(r => r.Applied).Should().Be(12);
        reports.Count(r => r.Applied == 12).Should().Be(1);
        (await HistoryAsync(db)).Select(h => h.Rank).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12);
    }

    [Fact]
    public async Task Migrate_releasesAdvisoryLock()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(EmbeddedScripts());

        (await db.ScalarAsync<long>("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND database = (SELECT oid FROM pg_database WHERE datname = current_database())"))
            .Should().Be(0);
    }

    [Fact]
    public async Task Migrate_cancelledBeforeStart_throwsOperationCanceled()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = async () => await RunnerFor(db).MigrateAsync(EmbeddedScripts(), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
