using FinSight.Api.Startup;
using FinSight.SharedKernel.Migrations;
using Npgsql;

namespace FinSight.IntegrationTests.Support;

// OPUS-ARCH §8: yerel PostgreSQL'de şablon veritabanı. Başta finsight_test_template yeniden kurulur ve MigrationRunner ile migrate edilir;
// her test kendi veritabanını `CREATE DATABASE ... TEMPLATE` ile (migration tekrarlamadan, milisaniyeler içinde) alır ve sonda DROP ... WITH (FORCE).
// Gerçek `finsight` veritabanına ASLA dokunulmaz: yalnızca finsight_test_ önekli adlar yaratılır/silinir.
public sealed class PostgresTemplateFixture : IAsyncLifetime
{
    public const string TemplateName = "finsight_test_template";
    private const string NamePrefix = "finsight_test_";

    private readonly List<string> _created = [];
    private readonly object _lock = new();

    // FINSIGHT_TEST_PG: sunucu bağlantısı (veritabanı adı olmadan). Varsayılan yerel postgres/postgres
    public static string ServerConnectionString { get; } =
        Environment.GetEnvironmentVariable("FINSIGHT_TEST_PG") ?? "Host=localhost;Username=postgres;Password=postgres";

    private static string AdminConnectionString => new NpgsqlConnectionStringBuilder(ServerConnectionString)
    {
        Database = "postgres",
        Pooling = false,
    }.ConnectionString;

    public static string ConnectionStringFor(string database) => new NpgsqlConnectionStringBuilder(ServerConnectionString)
    {
        Database = database,
        // Test veritabanı silinirken açık bağlantı kalmasın diye havuz kapalı
        Pooling = false,
    }.ConnectionString;

    public async Task InitializeAsync()
    {
        await DropAsync(TemplateName);
        await ExecuteAdminAsync($"CREATE DATABASE \"{TemplateName}\"");
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);
        await new MigrationRunner(ConnectionStringFor(TemplateName)).MigrateAsync(scripts);
    }

    public async Task DisposeAsync()
    {
        string[] leftovers;
        lock (_lock)
        {
            leftovers = [.. _created];
        }
        foreach (var name in leftovers)
        {
            await DropAsync(name);
        }
        await DropAsync(TemplateName);
    }

    // Migrate edilmiş şablonun kopyası (V1-V5 uygulanmış, flyway_schema_history dolu)
    public Task<TestDatabase> CreateDatabaseAsync() => CreateAsync(template: TemplateName);

    // Boş veritabanı (migration testleri için)
    public Task<TestDatabase> CreateEmptyDatabaseAsync() => CreateAsync(template: null);

    private async Task<TestDatabase> CreateAsync(string? template)
    {
        var name = NamePrefix + Guid.NewGuid().ToString("N");
        var templateClause = template is null ? string.Empty : $" TEMPLATE \"{template}\"";
        await ExecuteAdminAsync($"CREATE DATABASE \"{name}\"{templateClause}");
        lock (_lock)
        {
            _created.Add(name);
        }
        return new TestDatabase(name, ConnectionStringFor(name), DropOwnedAsync);
    }

    private async Task DropOwnedAsync(string name)
    {
        await DropAsync(name);
        lock (_lock)
        {
            _created.Remove(name);
        }
    }

    private static async Task DropAsync(string name)
    {
        // Güvenlik: yalnızca test önekli veritabanları silinir
        if (!name.StartsWith(NamePrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Refusing to drop database '{name}'");
        }
        await ExecuteAdminAsync($"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)");
    }

    private static async Task ExecuteAdminAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

// Tek bir testin veritabanı; Dispose'ta silinir
public sealed class TestDatabase(string name, string connectionString, Func<string, Task> drop) : IAsyncDisposable
{
    public string Name { get; } = name;

    public string ConnectionString { get; } = connectionString;

    // Java tarzı JDBC URL (SPRING_DATASOURCE_URL / DB_URL testleri için)
    public string JdbcUrl
    {
        get
        {
            var b = new NpgsqlConnectionStringBuilder(ConnectionString);
            return $"jdbc:postgresql://{b.Host}:{b.Port}/{b.Database}";
        }
    }

    public string Username => new NpgsqlConnectionStringBuilder(ConnectionString).Username!;

    public string Password => new NpgsqlConnectionStringBuilder(ConnectionString).Password!;

    public async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    public async Task<T?> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (parameterName, value) in parameters)
        {
            command.Parameters.AddWithValue(parameterName, value);
        }
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || await reader.IsDBNullAsync(0))
        {
            return default;
        }
        // GetFieldValue<T>: timestamptz -> DateTimeOffset, bigint -> long vb. doğrudan eşlenir
        return await reader.GetFieldValueAsync<T>(0);
    }

    public async Task<int> ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (parameterName, value) in parameters)
        {
            command.Parameters.AddWithValue(parameterName, value);
        }
        return await command.ExecuteNonQueryAsync();
    }

    public async Task<List<string>> StringsAsync(string sql)
    {
        var result = new List<string>();
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            result.Add(reader.GetString(0));
        }
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await drop(Name);
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<PostgresTemplateFixture>
{
    // Tüm veritabanı testleri tek koleksiyonda: şablon bir kez kurulur, sınıflar sırayla çalışır
    public const string Name = "Database";
}
