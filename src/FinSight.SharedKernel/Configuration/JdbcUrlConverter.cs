using System.Globalization;
using Npgsql;

namespace FinSight.SharedKernel.Configuration;

// Java DB_URL / SPRING_DATASOURCE_URL "jdbc:postgresql://host:port/db?param=..." biçiminde; Npgsql bağlantı dizesine çevrilir.
// Aynı .env/compose dosyası iki platformda da çalışsın diye. "jdbc:" ile başlamayan değer zaten Npgsql dizesi sayılır.
public static class JdbcUrlConverter
{
    private const string Prefix = "jdbc:postgresql:";

    public static string ToNpgsql(string url, string? username, string? password)
    {
        var builder = new NpgsqlConnectionStringBuilder();
        if (url.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            ApplyJdbc(builder, url[Prefix.Length..]);
        }
        else
        {
            try
            {
                builder.ConnectionString = url;
            }
            catch (ArgumentException e)
            {
                throw new SettingsException("Database URL is neither a jdbc:postgresql URL nor a valid Npgsql connection string", e);
            }
        }

        // Java: spring.datasource.username/password ayrı özelliklerdir ve URL'deki user/password sorgu parametresini ezer
        if (!string.IsNullOrEmpty(username))
        {
            builder.Username = username;
        }
        if (password is not null)
        {
            builder.Password = password;
        }
        return builder.ConnectionString;
    }

    private static void ApplyJdbc(NpgsqlConnectionStringBuilder builder, string rest)
    {
        if (!rest.StartsWith("//", StringComparison.Ordinal))
        {
            // jdbc:postgresql:dbname biçimi (yerel makine, varsayılan port)
            rest = "//localhost/" + rest;
        }
        rest = rest[2..];

        var query = string.Empty;
        var q = rest.IndexOf('?');
        if (q >= 0)
        {
            query = rest[(q + 1)..];
            rest = rest[..q];
        }

        var slash = rest.IndexOf('/');
        var authority = slash >= 0 ? rest[..slash] : rest;
        var database = slash >= 0 ? Uri.UnescapeDataString(rest[(slash + 1)..]) : string.Empty;

        // Çoklu host: "h1:5432,h2:5433" → Npgsql Host=h1,h2 + Port=(ilki)
        var hosts = new List<string>();
        int? port = null;
        foreach (var part in authority.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var (host, hostPort) = SplitHostPort(part);
            hosts.Add(host);
            port ??= hostPort;
        }
        builder.Host = hosts.Count > 0 ? string.Join(',', hosts) : "localhost";
        builder.Port = port ?? 5432;
        if (database.Length > 0)
        {
            builder.Database = database;
        }

        // ssl ve sslmode birbirini etkiler ve sırası önemsizdir: önce hepsi toplanır, sonra pgjdbc önceliğiyle çözülür
        string? ssl = null;
        string? sslMode = null;
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var key = Uri.UnescapeDataString(eq >= 0 ? pair[..eq] : pair);
            var value = eq >= 0 ? Uri.UnescapeDataString(pair[(eq + 1)..]) : string.Empty;
            switch (key.ToLowerInvariant())
            {
                case "ssl":
                    ssl = value;
                    break;
                case "sslmode":
                    sslMode = value;
                    break;
                default:
                    ApplyParameter(builder, key, value);
                    break;
            }
        }
        ApplySsl(builder, ssl, sslMode);
    }

    // pgjdbc SslMode.of: sslmode verilmişse O geçerlidir (ssl yok sayılır); yoksa ssl=true ya da boş "ssl=" -> VERIFY_FULL
    // (Npgsql'in Require'ı sertifikayı doğrulamaz, yani sessizce zayıflardı); ssl=false -> kapalı. İkisi de yoksa Npgsql varsayılanı kalır
    private static void ApplySsl(NpgsqlConnectionStringBuilder builder, string? ssl, string? sslMode)
    {
        if (sslMode is not null)
        {
            builder.SslMode = sslMode.ToLowerInvariant() switch
            {
                "disable" => SslMode.Disable,
                "allow" => SslMode.Allow,
                "prefer" => SslMode.Prefer,
                "require" => SslMode.Require,
                "verify-ca" => SslMode.VerifyCA,
                "verify-full" => SslMode.VerifyFull,
                _ => throw new SettingsException("Database URL contains an unsupported sslmode"),
            };
        }
        else if (ssl is not null)
        {
            if (ssl.Length == 0 || ssl.Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                builder.SslMode = SslMode.VerifyFull;
            }
            else if (ssl.Equals("false", StringComparison.OrdinalIgnoreCase))
            {
                builder.SslMode = SslMode.Disable;
            }
        }
    }

    private static (string Host, int? Port) SplitHostPort(string part)
    {
        if (part.StartsWith('['))
        {
            // IPv6: [::1]:5432
            var end = part.IndexOf(']');
            if (end > 0)
            {
                var host = part[1..end];
                var tail = part[(end + 1)..];
                return (host, tail.StartsWith(':') ? ParsePort(tail[1..]) : null);
            }
        }
        var colon = part.LastIndexOf(':');
        return colon >= 0 ? (part[..colon], ParsePort(part[(colon + 1)..])) : (part, null);
    }

    private static int? ParsePort(string value)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p is > 0 and <= 65535
            ? p
            : throw new SettingsException("Database URL contains an invalid port");

    // Yalnızca anlamı net olan pgjdbc parametreleri; bilinmeyenler (ör. reWriteBatchInserts) Npgsql karşılığı olmadığından yok sayılır
    private static void ApplyParameter(NpgsqlConnectionStringBuilder builder, string key, string value)
    {
        switch (key.ToLowerInvariant())
        {
            case "user":
                builder.Username = value;
                break;
            case "password":
                builder.Password = value;
                break;
            case "currentschema":
                builder.SearchPath = value;
                break;
            case "applicationname":
                builder.ApplicationName = value;
                break;
            case "connecttimeout":
                if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
                {
                    builder.Timeout = seconds;
                }
                break;
        }
    }
}
