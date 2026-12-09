using FinSight.SharedKernel.Configuration;
using Npgsql;

namespace FinSight.UnitTests.Configuration;

public class DatabaseUrlTests
{
    private static NpgsqlConnectionStringBuilder Convert(string url, string? user = null, string? password = null)
        => new(DatabaseUrl.ToConnectionString(url, user, password));

    [Fact]
    public void ToConnectionString_defaultUrl_mapsHostPortDatabase()
    {
        var b = Convert("postgresql://localhost:5432/finsight", "postgres", "secret");

        b.Host.Should().Be("localhost");
        b.Port.Should().Be(5432);
        b.Database.Should().Be("finsight");
        b.Username.Should().Be("postgres");
        b.Password.Should().Be("secret");
    }

    [Fact]
    public void ToConnectionString_portMissing_usesDefault5432()
    {
        var b = Convert("postgresql://db.internal/finsight");

        b.Host.Should().Be("db.internal");
        b.Port.Should().Be(5432);
    }

    [Fact]
    public void ToConnectionString_queryParameters_mapKnownOnesAndIgnoreUnknown()
    {
        var b = Convert("postgresql://h:6543/db?sslmode=require&search_path=app&application_name=fs&connect_timeout=7&unknown=true&user=u1&password=p1");

        b.SslMode.Should().Be(SslMode.Require);
        b.SearchPath.Should().Be("app");
        b.ApplicationName.Should().Be("fs");
        b.Timeout.Should().Be(7);
        b.Username.Should().Be("u1");
        b.Password.Should().Be("p1");
    }

    [Fact]
    public void ToConnectionString_explicitUsernameAndPassword_overrideUrlParameters()
    {
        var b = Convert("postgresql://h/db?user=u1&password=p1", "u2", "p2");

        b.Username.Should().Be("u2");
        b.Password.Should().Be("p2");
    }

    [Fact]
    public void ToConnectionString_ipv6Host_isUnbracketed()
    {
        var b = Convert("postgresql://[::1]:5433/db");

        b.Host.Should().Be("::1");
        b.Port.Should().Be(5433);
    }

    [Fact]
    public void ToConnectionString_multipleHosts_joinedWithComma()
    {
        var b = Convert("postgresql://a:5432,b:5433/db");

        b.Host.Should().Be("a,b");
        b.Port.Should().Be(5432);
    }

    [Fact]
    public void ToConnectionString_passwordWithSpecialCharacters_roundTrips()
    {
        const string password = "p;a=s s'\"w;o=rd";
        var b = Convert("postgresql://h/db", "u", password);

        b.Password.Should().Be(password);
    }

    [Fact]
    public void ToConnectionString_alreadyNpgsqlString_passesThrough()
    {
        var b = Convert("Host=pg;Database=x;Port=1234", "u", "p");

        b.Host.Should().Be("pg");
        b.Database.Should().Be("x");
        b.Port.Should().Be(1234);
        b.Username.Should().Be("u");
    }

    [Fact]
    public void ToConnectionString_userInfoInUrl_isUsedWhenNoExplicitCredentials()
    {
        var b = Convert("postgres://app:s%40cret@db:6000/finsight");

        b.Host.Should().Be("db");
        b.Port.Should().Be(6000);
        b.Username.Should().Be("app");
        b.Password.Should().Be("s@cret");
    }

    [Theory]
    [InlineData("postgresql://h:abc/db")]
    [InlineData("postgresql://h:99999/db")]
    [InlineData("postgresql://h/db?sslmode=bogus")]
    public void ToConnectionString_invalid_throwsSettingsException(string url)
    {
        var act = () => DatabaseUrl.ToConnectionString(url, "u", "p");

        act.Should().Throw<SettingsException>();
    }

    [Theory]
    [InlineData("sslmode=disable", SslMode.Disable)]
    [InlineData("sslmode=prefer", SslMode.Prefer)]
    [InlineData("sslmode=require", SslMode.Require)]
    [InlineData("sslmode=verify-ca", SslMode.VerifyCA)]
    [InlineData("sslmode=verify-full", SslMode.VerifyFull)]
    public void ToConnectionString_sslmode_isMapped(string query, SslMode expected)
        => Convert($"postgresql://h/db?{query}").SslMode.Should().Be(expected);

    [Fact]
    public void ToConnectionString_noSslParameter_leavesNpgsqlDefault()
        => Convert("postgresql://h/db").SslMode.Should().Be(new NpgsqlConnectionStringBuilder().SslMode);
}
