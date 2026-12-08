using FinSight.Api.Startup;
using FinSight.IntegrationTests.Support;
using FinSight.SharedKernel.Migrations;

namespace FinSight.IntegrationTests.Migrations;

[Collection(DatabaseCollection.Name)]
public class MigrationRunnerTests(PostgresTemplateFixture fixture)
{
    private static IReadOnlyList<MigrationScript> JavaScripts() => MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);

    private static MigrationRunner RunnerFor(TestDatabase db) => new(db.ConnectionString);

    private sealed record HistoryRow(int Rank, string? Version, string Description, string Type, string Script, int? Checksum, string InstalledBy, int ExecutionTime, bool Success);

    private static async Task<List<HistoryRow>> HistoryAsync(TestDatabase db)
    {
        var rows = new List<HistoryRow>();
        await using var connection = await db.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT installed_rank, version, description, type, script, checksum, installed_by, execution_time, success FROM flyway_schema_history ORDER BY installed_rank",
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

    // ---- boş veritabanında V1-V5 ----

    [Fact]
    public async Task Migrate_emptyDatabase_appliesAllFiveMigrationsAndRecordsFlywayHistory()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        var report = await RunnerFor(db).MigrateAsync(JavaScripts());

        report.Should().Be(new MigrationReport(5, 0));
        var history = await HistoryAsync(db);
        history.Select(h => h.Rank).Should().Equal(1, 2, 3, 4, 5);
        history.Select(h => h.Version).Should().Equal("1", "2", "3", "4", "5");
        history.Select(h => h.Description).Should().Equal(
            "create users", "create user identities", "create email verification tokens", "add pending email to users", "create refresh tokens");
        history.Select(h => h.Script).Should().Equal(
            "V1__create_users.sql", "V2__create_user_identities.sql", "V3__create_email_verification_tokens.sql",
            "V4__add_pending_email_to_users.sql", "V5__create_refresh_tokens.sql");
        history.Select(h => h.Checksum).Should().Equal(1446329963, -758880030, 468865465, -577843448, 785918110);
        history.Should().OnlyContain(h => h.Type == "SQL" && h.Success && h.InstalledBy == "postgres" && h.ExecutionTime >= 0);
    }

    [Fact]
    public async Task Migrate_emptyDatabase_createsTablesWithJavaNames()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(JavaScripts());

        var tables = await db.StringsAsync("SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY 1");
        tables.Should().Equal("email_verification_tokens", "flyway_schema_history", "refresh_tokens", "user_identities", "users");
    }

    [Fact]
    public async Task Migrate_emptyDatabase_createsConstraintsAndIndexesWithExactJavaSqlNames()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(JavaScripts());

        var constraints = await db.StringsAsync(
            "SELECT conname FROM pg_constraint c JOIN pg_namespace n ON n.oid = c.connamespace WHERE n.nspname = 'public' AND c.contype IN ('p','u','f','c') AND conrelid::regclass::text <> 'flyway_schema_history' ORDER BY 1");
        constraints.Should().Equal(
            "chk_email_verification_tokens_expires",
            "chk_refresh_tokens_expires",
            "chk_user_identities_external_puid",
            "chk_user_identities_local_password",
            "chk_user_identities_provider",
            "chk_users_pending_email_differs",
            "fk_email_verification_tokens_user",
            "fk_refresh_tokens_user",
            "fk_user_identities_user",
            "pk_email_verification_tokens",
            "pk_refresh_tokens",
            "pk_user_identities",
            "pk_users",
            "uk_email_verification_tokens_token_hash",
            "uk_refresh_tokens_token_hash",
            "uk_user_identities_provider_puid",
            "uk_user_identities_user_provider",
            "uk_users_email",
            "uk_users_phone");

        var indexes = await db.StringsAsync("SELECT indexname FROM pg_indexes WHERE schemaname = 'public' AND tablename <> 'flyway_schema_history' ORDER BY 1");
        indexes.Should().Equal(
            "idx_refresh_tokens_family_id",
            "idx_refresh_tokens_user_id",
            "pk_email_verification_tokens",
            "pk_refresh_tokens",
            "pk_user_identities",
            "pk_users",
            "uk_email_verification_tokens_token_hash",
            "uk_email_verification_tokens_user_active",
            "uk_refresh_tokens_token_hash",
            "uk_user_identities_provider_puid",
            "uk_user_identities_user_provider",
            "uk_users_email",
            "uk_users_phone");
        (await db.ScalarAsync<string>("SELECT indexdef FROM pg_indexes WHERE indexname = 'uk_email_verification_tokens_user_active'"))
            .Should().Be("CREATE UNIQUE INDEX uk_email_verification_tokens_user_active ON public.email_verification_tokens USING btree (user_id) WHERE (used_at IS NULL)");
    }

    [Fact]
    public async Task Migrate_emptyDatabase_usersTableHasJavaColumnsTypesAndDefaults()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(JavaScripts());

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
    public async Task Migrate_createsFlywayHistoryTableWithFlywayDdl()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(JavaScripts());

        var columns = await db.StringsAsync(
            "SELECT column_name || ':' || data_type || ':' || coalesce(character_maximum_length::text, '-') || ':' || is_nullable || ':' || coalesce(column_default, '-') " +
            "FROM information_schema.columns WHERE table_name = 'flyway_schema_history' ORDER BY ordinal_position");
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
        (await db.StringsAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'flyway_schema_history'::regclass")).Should().Equal("flyway_schema_history_pk");
        (await db.StringsAsync("SELECT indexdef FROM pg_indexes WHERE tablename = 'flyway_schema_history' AND indexname = 'flyway_schema_history_s_idx'"))
            .Should().Equal("CREATE INDEX flyway_schema_history_s_idx ON public.flyway_schema_history USING btree (success)");
    }

    [Fact]
    public async Task Migrate_checkConstraintsFromJavaSql_areEnforced()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());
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

    // ---- idempotency ----

    [Fact]
    public async Task Migrate_secondRun_isNoOp()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());
        var before = await HistoryAsync(db);

        var report = await RunnerFor(db).MigrateAsync(JavaScripts());

        report.Should().Be(new MigrationReport(0, 5));
        (await HistoryAsync(db)).Should().BeEquivalentTo(before, o => o.WithStrictOrdering());
    }

    [Fact]
    public async Task Migrate_templateDatabase_isAlreadyMigrated()
    {
        await using var db = await fixture.CreateDatabaseAsync();

        var report = await RunnerFor(db).MigrateAsync(JavaScripts());

        report.Should().Be(new MigrationReport(0, 5));
    }

    [Fact]
    public async Task Migrate_newerMigrationAdded_appliesOnlyThePendingOne()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());
        var scripts = JavaScripts().Append(MigrationScript.Create("V6__add_note.sql", "ALTER TABLE users ADD COLUMN note TEXT;")).ToList();

        var report = await RunnerFor(db).MigrateAsync(scripts);

        report.Should().Be(new MigrationReport(1, 5));
        (await HistoryAsync(db)).Last().Should().Match<HistoryRow>(h => h.Rank == 6 && h.Version == "6" && h.Description == "add note");
        (await db.ScalarAsync<string>("SELECT column_name FROM information_schema.columns WHERE table_name = 'users' AND column_name = 'note'")).Should().Be("note");
    }

    [Fact]
    public async Task Migrate_lineEndingChange_doesNotBreakChecksumValidation()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());
        var crlf = JavaScripts().Select(s => MigrationScript.Create(s.Script, s.Sql.Replace("\n", "\r\n"))).ToList();

        var act = async () => await RunnerFor(db).MigrateAsync(crlf);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Migrate_javaFlywayDatabase_isAdoptedWithoutReapplying()
    {
        // Java uygulaması (Flyway) ile açılmış veritabanı: tablolar ve flyway_schema_history VAR, kayıtlar Flyway'in checksum'larıyla
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        foreach (var script in JavaScripts())
        {
            await db.ExecuteAsync(script.Sql);
        }
        await RunnerFor(db).MigrateAsync([]);   // yalnızca history tablosunu kur (kayıt yok, kod tarafı boş)
        var rank = 0;
        foreach (var script in JavaScripts())
        {
            await db.ExecuteAsync(
                "INSERT INTO flyway_schema_history (installed_rank, version, description, type, script, checksum, installed_by, execution_time, success) VALUES (@r, @v, @d, 'SQL', @s, @c, 'postgres', 5, TRUE)",
                ("r", ++rank), ("v", script.Version), ("d", script.Description), ("s", script.Script), ("c", script.Checksum));
        }

        var report = await RunnerFor(db).MigrateAsync(JavaScripts());

        report.Should().Be(new MigrationReport(0, 5));
    }

    // ---- hata durumları ----

    [Fact]
    public async Task Migrate_checksumChangedInDatabase_failsWithMismatch()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());
        await db.ExecuteAsync("UPDATE flyway_schema_history SET checksum = checksum + 1 WHERE version = '2'");

        var act = async () => await RunnerFor(db).MigrateAsync(JavaScripts());

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("checksum mismatch").And.Contain("V2__create_user_identities.sql");
    }

    [Fact]
    public async Task Migrate_scriptContentChanged_failsWithMismatchAndAppliesNothingMore()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());
        var tampered = JavaScripts().Select(s => s.Version == "1" ? MigrationScript.Create(s.Script, s.Sql + "\n-- edited") : s)
            .Append(MigrationScript.Create("V6__extra.sql", "CREATE TABLE should_not_exist (id INT);")).ToList();

        var act = async () => await RunnerFor(db).MigrateAsync(tampered);

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("checksum mismatch");
        (await db.ScalarAsync<string>("SELECT to_regclass('should_not_exist')::text")).Should().BeNull();
        (await HistoryAsync(db)).Should().HaveCount(5);
    }

    [Fact]
    public async Task Migrate_descriptionChanged_fails()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());
        await db.ExecuteAsync("UPDATE flyway_schema_history SET description = 'something else' WHERE version = '3'");

        var act = async () => await RunnerFor(db).MigrateAsync(JavaScripts());

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("description mismatch");
    }

    [Fact]
    public async Task Migrate_appliedMigrationMissingLocally_fails()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());

        var act = async () => await RunnerFor(db).MigrateAsync(JavaScripts().Where(s => s.Version != "5").ToList());

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("not resolved locally");
    }

    [Fact]
    public async Task Migrate_outOfOrderPendingMigration_fails()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var all = JavaScripts();
        await RunnerFor(db).MigrateAsync(all.Where(s => s.Version is "1" or "3").ToList());

        var act = async () => await RunnerFor(db).MigrateAsync(all);

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("out-of-order");
        (await HistoryAsync(db)).Should().HaveCount(2);
    }

    [Fact]
    public async Task Migrate_previousFailedHistoryRow_stopsTheRun()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        await RunnerFor(db).MigrateAsync(JavaScripts());
        await db.ExecuteAsync("UPDATE flyway_schema_history SET success = FALSE WHERE version = '5'");

        var act = async () => await RunnerFor(db).MigrateAsync(JavaScripts());

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("failed migration");
    }

    [Fact]
    public async Task Migrate_failingScript_rollsBackItsOwnTransactionOnly()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var broken = JavaScripts().Take(2).Append(MigrationScript.Create(
            "V3__broken.sql", "CREATE TABLE half_done (id INT);\nINSERT INTO table_that_does_not_exist VALUES (1);")).ToList();

        var act = async () => await RunnerFor(db).MigrateAsync(broken);

        (await act.Should().ThrowAsync<MigrationException>()).Which.Message.Should().Contain("V3__broken.sql");
        // V1-V2 kendi transaction'larında commit oldu, V3'ün yarım DDL'i ve geçmiş kaydı YOK
        (await HistoryAsync(db)).Select(h => h.Version).Should().Equal("1", "2");
        (await db.ScalarAsync<string>("SELECT to_regclass('half_done')::text")).Should().BeNull();
        (await db.ScalarAsync<string>("SELECT to_regclass('user_identities')::text")).Should().Be("user_identities");
    }

    [Fact]
    public async Task Migrate_failedRun_canBeRetriedAfterFixing()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        var broken = JavaScripts().Take(1).Append(MigrationScript.Create("V2__x.sql", "SELECT * FROM nope;")).ToList();
        var act = async () => await RunnerFor(db).MigrateAsync(broken);
        await act.Should().ThrowAsync<MigrationException>();

        var report = await RunnerFor(db).MigrateAsync(JavaScripts());

        report.Should().Be(new MigrationReport(4, 1));
    }

    [Fact]
    public async Task Migrate_concurrentRunners_applyEachMigrationExactlyOnce()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        var reports = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RunnerFor(db).MigrateAsync(JavaScripts())));

        reports.Sum(r => r.Applied).Should().Be(5);
        reports.Count(r => r.Applied == 5).Should().Be(1);
        (await HistoryAsync(db)).Select(h => h.Rank).Should().Equal(1, 2, 3, 4, 5);
    }

    [Fact]
    public async Task Migrate_releasesAdvisoryLock()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();

        await RunnerFor(db).MigrateAsync(JavaScripts());

        (await db.ScalarAsync<long>("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND database = (SELECT oid FROM pg_database WHERE datname = current_database())"))
            .Should().Be(0);
    }

    [Fact]
    public async Task Migrate_cancelledBeforeStart_throwsOperationCanceled()
    {
        await using var db = await fixture.CreateEmptyDatabaseAsync();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = async () => await RunnerFor(db).MigrateAsync(JavaScripts(), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
