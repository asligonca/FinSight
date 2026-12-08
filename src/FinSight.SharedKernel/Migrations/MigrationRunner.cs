using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace FinSight.SharedKernel.Migrations;

public sealed record MigrationReport(int Applied, int AlreadyApplied);

// Flyway uyumlu migration runner (OPUS-ARCH §3). Flyway ile aynı flyway_schema_history tablosunu ve checksum'ı kullanır;
// böylece Java ile açılmış bir veritabanı doğrudan devralınır. Baseline yok: boş veritabanı V1'den başlar.
// Kurallar: pg_advisory_lock (çok örnekli açılışta seri), her migration AYRI transaction, checksum/açıklama değişmişse DUR,
// uygulanmış ama kodda olmayan migration'da DUR, uygulanmış en yüksek sürümden DÜŞÜK bekleyen migration'da DUR (out-of-order yok).
public sealed class MigrationRunner(string connectionString, ILogger<MigrationRunner>? logger = null)
{
    // Sabit, FinSight'a özgü advisory lock anahtarı
    private const long AdvisoryLockKey = 0x46_69_6E_53_69_67_68_74; // "FinSight"

    private const string TableName = "flyway_schema_history";

    // Flyway'in PostgreSQL için ürettiği DDL (şema = bağlantının geçerli şeması, varsayılan public)
    private const string CreateHistoryTableSql = """
        CREATE TABLE flyway_schema_history (
            installed_rank INT NOT NULL,
            version VARCHAR(50),
            description VARCHAR(200) NOT NULL,
            type VARCHAR(20) NOT NULL,
            script VARCHAR(1000) NOT NULL,
            checksum INTEGER,
            installed_by VARCHAR(100) NOT NULL,
            installed_on TIMESTAMP NOT NULL DEFAULT now(),
            execution_time INTEGER NOT NULL,
            success BOOLEAN NOT NULL
        );
        ALTER TABLE flyway_schema_history ADD CONSTRAINT flyway_schema_history_pk PRIMARY KEY (installed_rank);
        CREATE INDEX flyway_schema_history_s_idx ON flyway_schema_history (success);
        """;

    private sealed record AppliedRow(int Rank, string? Version, string Description, string Type, string Script, int? Checksum, bool Success);

    public async Task<MigrationReport> MigrateAsync(IReadOnlyList<MigrationScript> scripts, CancellationToken cancellationToken = default)
    {
        // Havuzlama kapalı: kilit oturum düzeyindedir, bağlantı kapanınca kesin serbest kalsın
        var csb = new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false };
        await using var connection = new NpgsqlConnection(csb.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        await ExecuteAsync(connection, "SELECT pg_advisory_lock(@k)", cancellationToken, ("k", AdvisoryLockKey));
        try
        {
            return await MigrateLockedAsync(connection, scripts, cancellationToken);
        }
        finally
        {
            // Bağlantı hata sonrası bozuksa kilit zaten oturumla düşer; unlock hatası asıl hatayı gizlemesin
            try
            {
                await ExecuteAsync(connection, "SELECT pg_advisory_unlock(@k)", CancellationToken.None, ("k", AdvisoryLockKey));
            }
            catch (Exception e) when (e is NpgsqlException or InvalidOperationException)
            {
                logger?.LogDebug(e, "pg_advisory_unlock failed; the lock is released when the session ends");
            }
        }
    }

    private async Task<MigrationReport> MigrateLockedAsync(NpgsqlConnection connection, IReadOnlyList<MigrationScript> scripts, CancellationToken ct)
    {
        await EnsureHistoryTableAsync(connection, ct);
        var applied = await ReadAppliedAsync(connection, ct);
        Validate(applied, scripts);

        var appliedVersions = applied.Where(a => a.Version is not null).Select(a => a.Version!).ToList();
        var highest = appliedVersions.Count == 0
            ? null
            : appliedVersions.OrderBy(v => v, Comparer<string>.Create(MigrationScript.CompareVersions)).Last();

        var pending = scripts.Where(s => !appliedVersions.Any(v => MigrationScript.CompareVersions(v, s.Version) == 0)).ToList();
        foreach (var s in pending)
        {
            if (highest is not null && MigrationScript.CompareVersions(s.Version, highest) < 0)
            {
                throw new MigrationException(
                    $"Detected resolved migration not applied to database: {s.Version} ({s.Script}); applied versions already include a newer version {highest} (out-of-order migrations are not allowed)");
            }
        }

        var rank = applied.Count == 0 ? 0 : applied.Max(a => a.Rank);
        foreach (var script in pending)
        {
            rank++;
            await ApplyAsync(connection, script, rank, ct);
        }
        return new MigrationReport(pending.Count, applied.Count);
    }

    private static void Validate(IReadOnlyList<AppliedRow> applied, IReadOnlyList<MigrationScript> scripts)
    {
        foreach (var row in applied)
        {
            if (!row.Success)
            {
                throw new MigrationException($"Detected failed migration to version {row.Version} ({row.Description}); fix the database manually");
            }
            if (row.Version is null)
            {
                // Tekrarlanabilir (R__) migration bu runner'ın kapsamı dışında
                throw new MigrationException($"Applied migration '{row.Script}' has no version; repeatable migrations are not supported");
            }

            var local = scripts.FirstOrDefault(s => MigrationScript.CompareVersions(s.Version, row.Version) == 0);
            if (local is null)
            {
                throw new MigrationException($"Detected applied migration not resolved locally: {row.Version} ({row.Description})");
            }
            if (row.Checksum != local.Checksum)
            {
                throw new MigrationException(
                    $"Migration checksum mismatch for migration version {row.Version} ({local.Script}): applied checksum {row.Checksum}, resolved checksum {local.Checksum}");
            }
            if (!string.Equals(row.Description, local.Description, StringComparison.Ordinal))
            {
                throw new MigrationException(
                    $"Migration description mismatch for migration version {row.Version}: applied '{row.Description}', resolved '{local.Description}'");
            }
        }
    }

    private async Task ApplyAsync(NpgsqlConnection connection, MigrationScript script, int rank, CancellationToken ct)
    {
        logger?.LogInformation("Migrating to version {Version} - {Description}", script.Version, script.Description);
        var watch = Stopwatch.StartNew();
        await using var tx = await connection.BeginTransactionAsync(ct);
        try
        {
            await using (var cmd = new NpgsqlCommand(script.Sql, connection, tx))
            {
                await cmd.ExecuteNonQueryAsync(ct);
            }

            await using var insert = new NpgsqlCommand(
                $"INSERT INTO {TableName} (installed_rank, version, description, type, script, checksum, installed_by, execution_time, success) " +
                "VALUES (@rank, @version, @description, 'SQL', @script, @checksum, current_user, @time, TRUE)",
                connection, tx);
            insert.Parameters.AddWithValue("rank", rank);
            insert.Parameters.AddWithValue("version", script.Version);
            insert.Parameters.AddWithValue("description", script.Description);
            insert.Parameters.AddWithValue("script", script.Script);
            insert.Parameters.AddWithValue("checksum", script.Checksum);
            insert.Parameters.AddWithValue("time", (int)watch.ElapsedMilliseconds);
            await insert.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Postgres DDL transaction'ı geri alınır: yarım şema ve başarısız satır kalmaz (Flyway de aynı)
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackError) when (rollbackError is NpgsqlException or InvalidOperationException)
            {
                logger?.LogDebug(rollbackError, "Rollback after failed migration also failed");
            }
            throw new MigrationException($"Migration {script.Script} failed: {e.Message}", e);
        }
    }

    private static async Task EnsureHistoryTableAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var exists = new NpgsqlCommand($"SELECT to_regclass('{TableName}') IS NOT NULL", connection);
        if ((bool)(await exists.ExecuteScalarAsync(ct))!)
        {
            return;
        }
        await using var tx = await connection.BeginTransactionAsync(ct);
        await using (var create = new NpgsqlCommand(CreateHistoryTableSql, connection, tx))
        {
            await create.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    private static async Task<IReadOnlyList<AppliedRow>> ReadAppliedAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        var rows = new List<AppliedRow>();
        await using var cmd = new NpgsqlCommand(
            $"SELECT installed_rank, version, description, type, script, checksum, success FROM {TableName} ORDER BY installed_rank",
            connection);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add(new AppliedRow(
                reader.GetInt32(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetInt32(5),
                reader.GetBoolean(6)));
        }
        return rows;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
