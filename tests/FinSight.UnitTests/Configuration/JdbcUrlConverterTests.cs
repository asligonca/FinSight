using FinSight.SharedKernel.Configuration;
using Npgsql;

namespace FinSight.UnitTests.Configuration;

public class JdbcUrlConverterTests
{
    private static NpgsqlConnectionStringBuilder Convert(string url, string? user = null, string? password = null)
        => new(JdbcUrlConverter.ToNpgsql(url, user, password));

    [Fact]
    public void ToNpgsql_defaultJavaUrl_mapsHostPortDatabase()
    {
        var b = Convert("jdbc:postgresql://localhost:5432/finsight", "postgres", "secret");

        b.Host.Should().Be("localhost");
        b.Port.Should().Be(5432);
        b.Database.Should().Be("finsight");
        b.Username.Should().Be("postgres");
        b.Password.Should().Be("secret");
    }

    [Fact]
    public void ToNpgsql_portMissing_usesDefault5432()
    {
        var b = Convert("jdbc:postgresql://db.internal/finsight");

        b.Host.Should().Be("db.internal");
        b.Port.Should().Be(5432);
    }

    [Fact]
    public void ToNpgsql_queryParameters_mapKnownOnesAndIgnoreUnknown()
    {
        var b = Convert("jdbc:postgresql://h:6543/db?sslmode=require&currentSchema=app&ApplicationName=fs&connectTimeout=7&reWriteBatchInserts=true&user=u1&password=p1");

        b.SslMode.Should().Be(SslMode.Require);
        b.SearchPath.Should().Be("app");
        b.ApplicationName.Should().Be("fs");
        b.Timeout.Should().Be(7);
        b.Username.Should().Be("u1");
        b.Password.Should().Be("p1");
    }

    [Fact]
    public void ToNpgsql_explicitUsernameAndPassword_overrideUrlParameters()
    {
        var b = Convert("jdbc:postgresql://h/db?user=u1&password=p1", "u2", "p2");

        b.Username.Should().Be("u2");
        b.Password.Should().Be("p2");
    }

    [Fact]
    public void ToNpgsql_ipv6Host_isUnbracketed()
    {
        var b = Convert("jdbc:postgresql://[::1]:5433/db");

        b.Host.Should().Be("::1");
        b.Port.Should().Be(5433);
    }

    [Fact]
    public void ToNpgsql_multipleHosts_joinedWithComma()
    {
        var b = Convert("jdbc:postgresql://a:5432,b:5433/db");

        b.Host.Should().Be("a,b");
        b.Port.Should().Be(5432);
    }

    [Fact]
    public void ToNpgsql_passwordWithSpecialCharacters_roundTrips()
    {
        const string password = "p;a=s s'\"w;o=rd";
        var b = Convert("jdbc:postgresql://h/db", "u", password);

        b.Password.Should().Be(password);
    }

    [Fact]
    public void ToNpgsql_alreadyNpgsqlString_passesThrough()
    {
        var b = Convert("Host=pg;Database=x;Port=1234", "u", "p");

        b.Host.Should().Be("pg");
        b.Database.Should().Be("x");
        b.Port.Should().Be(1234);
        b.Username.Should().Be("u");
    }

    [Fact]
    public void ToNpgsql_databaseNameOnlyForm_usesLocalhost()
    {
        var b = Convert("jdbc:postgresql:finsight");

        b.Host.Should().Be("localhost");
        b.Database.Should().Be("finsight");
    }

    [Theory]
    [InlineData("jdbc:postgresql://h:abc/db")]
    [InlineData("jdbc:postgresql://h:99999/db")]
    [InlineData("jdbc:postgresql://h/db?sslmode=bogus")]
    public void ToNpgsql_invalid_throwsSettingsException(string url)
    {
        var act = () => JdbcUrlConverter.ToNpgsql(url, "u", "p");

        act.Should().Throw<SettingsException>();
    }

    // ---- Opus bulgusu 5: pgjdbc ssl/sslmode önceliği ----

    [Theory]
    [InlineData("ssl=true", SslMode.VerifyFull)]
    [InlineData("ssl=TRUE", SslMode.VerifyFull)]
    [InlineData("ssl=", SslMode.VerifyFull)]
    [InlineData("ssl", SslMode.VerifyFull)]
    [InlineData("ssl=false", SslMode.Disable)]
    [InlineData("ssl=true&sslmode=require", SslMode.Require)]
    [InlineData("sslmode=require&ssl=true", SslMode.Require)]
    [InlineData("sslmode=disable&ssl=true", SslMode.Disable)]
    [InlineData("ssl=true&sslmode=verify-ca", SslMode.VerifyCA)]
    [InlineData("ssl=false&sslmode=verify-full", SslMode.VerifyFull)]
    [InlineData("sslmode=prefer", SslMode.Prefer)]
    public void ToNpgsql_sslParameters_followPgjdbcPrecedence_regardlessOfOrder(string query, SslMode expected)
        => Convert($"jdbc:postgresql://h/db?{query}").SslMode.Should().Be(expected);

    [Fact]
    public void ToNpgsql_noSslParameter_leavesNpgsqlDefault()
        => Convert("jdbc:postgresql://h/db").SslMode.Should().Be(new NpgsqlConnectionStringBuilder().SslMode);
}
