using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace FinSight.SharedKernel.Persistence;

public sealed class SchemaValidationException(IReadOnlyList<string> problems)
    : Exception("Schema-validation failed: " + string.Join("; ", problems))
{
    public IReadOnlyList<string> Problems { get; } = problems;
}

// Java spring.jpa.hibernate.ddl-auto=validate karşılığı: EF modelini information_schema ile karşılaştırır.
// Hibernate tablo + kolon varlığını ve kolon TİPİNİ doğrular; biz buna uzunluk, NULL'lanabilirlik ve identity biçimini ekledik
// (migration SQL'i ile entity eşlemesinin sessizce ayrışmasını yakalamak için). DB'de fazladan kolon/tablo hata DEĞİLDİR (Hibernate gibi).
// Model boşken (henüz modül entity'si yok) doğrulama başarıyla geçer; entity eklendikçe kapsam kendiliğinden genişler.
public static partial class SchemaValidator
{
    [GeneratedRegex(@"^(?<base>[a-z ]+?)\s*(\((?<args>[^)]*)\))?$")]
    private static partial Regex StoreTypePattern();

    private sealed record DbColumn(string DataType, int? MaxLength, bool Nullable, string? IdentityGeneration);

    // Hata varsa SchemaValidationException fırlatır
    public static async Task ValidateAsync(FinSightDbContext context, CancellationToken cancellationToken = default)
    {
        var problems = await FindProblemsAsync(context, cancellationToken);
        if (problems.Count > 0)
        {
            throw new SchemaValidationException(problems);
        }
    }

    public static async Task<IReadOnlyList<string>> FindProblemsAsync(FinSightDbContext context, CancellationToken cancellationToken = default)
    {
        var relational = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var connection = (NpgsqlConnection)context.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync(cancellationToken);
        }

        try
        {
            var problems = new List<string>();
            var currentSchema = await ScalarAsync(connection, "SELECT current_schema()", cancellationToken) ?? "public";
            foreach (var table in relational.Tables.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                if (table.IsExcludedFromMigrations)
                {
                    continue;
                }

                var schema = table.Schema ?? currentSchema;
                var dbColumns = await ReadColumnsAsync(connection, schema, table.Name, cancellationToken);
                if (dbColumns.Count == 0)
                {
                    problems.Add($"Missing table: {schema}.{table.Name}");
                    continue;
                }

                foreach (var column in table.Columns.OrderBy(c => c.Name, StringComparer.Ordinal))
                {
                    if (!dbColumns.TryGetValue(column.Name, out var db))
                    {
                        problems.Add($"Schema-validation: missing column [{column.Name}] in table [{table.Name}]");
                        continue;
                    }
                    CompareColumn(table.Name, column, db, problems);
                }
            }
            return problems;
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    private static void CompareColumn(string table, IColumn column, DbColumn db, List<string> problems)
    {
        var (expectedType, expectedLength) = ParseStoreType(column.StoreType);
        var actualType = NormalizeType(db.DataType);
        if (expectedType != actualType)
        {
            problems.Add($"Schema-validation: wrong column type encountered in column [{column.Name}] in table [{table}]; found [{db.DataType}], expecting [{column.StoreType}]");
        }
        else if (expectedLength is not null && db.MaxLength is not null && expectedLength != db.MaxLength)
        {
            problems.Add($"Schema-validation: wrong column length in column [{column.Name}] in table [{table}]; found [{db.MaxLength}], expecting [{expectedLength}]");
        }

        if (column.IsNullable != db.Nullable)
        {
            problems.Add($"Schema-validation: wrong nullability in column [{column.Name}] in table [{table}]; found [{(db.Nullable ? "NULL" : "NOT NULL")}], expecting [{(column.IsNullable ? "NULL" : "NOT NULL")}]");
        }

        // GENERATED ALWAYS AS IDENTITY (Java: GenerationType.IDENTITY + SQL) ↔ UseIdentityAlwaysColumn
        var strategy = column.PropertyMappings.Select(m => m.Property.GetValueGenerationStrategy()).FirstOrDefault();
        var expectedIdentity = strategy switch
        {
            NpgsqlValueGenerationStrategy.IdentityAlwaysColumn => "ALWAYS",
            NpgsqlValueGenerationStrategy.IdentityByDefaultColumn => "BY DEFAULT",
            _ => null,
        };
        if (expectedIdentity != db.IdentityGeneration)
        {
            problems.Add($"Schema-validation: wrong identity generation in column [{column.Name}] in table [{table}]; found [{db.IdentityGeneration ?? "none"}], expecting [{expectedIdentity ?? "none"}]");
        }
    }

    private static (string Type, int? Length) ParseStoreType(string storeType)
    {
        var m = StoreTypePattern().Match(storeType.ToLowerInvariant());
        if (!m.Success)
        {
            return (NormalizeType(storeType), null);
        }
        var type = NormalizeType(m.Groups["base"].Value);
        int? length = null;
        if (type is "character varying" or "character" && int.TryParse(m.Groups["args"].Value, out var n))
        {
            length = n;
        }
        return (type, length);
    }

    private static string NormalizeType(string type) => type.Trim().ToLowerInvariant() switch
    {
        "varchar" => "character varying",
        "char" or "bpchar" => "character",
        "int" or "int4" => "integer",
        "int8" => "bigint",
        "int2" => "smallint",
        "bool" => "boolean",
        "timestamptz" => "timestamp with time zone",
        "timestamp" => "timestamp without time zone",
        var other => other,
    };

    private static async Task<Dictionary<string, DbColumn>> ReadColumnsAsync(NpgsqlConnection connection, string schema, string table, CancellationToken ct)
    {
        const string sql = """
            SELECT column_name, data_type, character_maximum_length, is_nullable, identity_generation
            FROM information_schema.columns
            WHERE table_schema = @schema AND table_name = @table
            """;
        var columns = new Dictionary<string, DbColumn>(StringComparer.Ordinal);
        await using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("schema", schema);
        cmd.Parameters.AddWithValue("table", table);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            columns[reader.GetString(0)] = new DbColumn(
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2),
                reader.GetString(3) == "YES",
                reader.IsDBNull(4) ? null : reader.GetString(4));
        }
        return columns;
    }

    private static async Task<string?> ScalarAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, connection);
        return (string?)await cmd.ExecuteScalarAsync(ct);
    }
}
