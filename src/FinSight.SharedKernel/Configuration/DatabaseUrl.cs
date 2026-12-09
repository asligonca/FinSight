using System.Globalization;
using Npgsql;

namespace FinSight.SharedKernel.Configuration;

public static class DatabaseUrl
{
    private static readonly string[] Schemes = ["postgresql://", "postgres://"];

    public static string ToConnectionString(string url, string? username, string? password)
    {
        var builder = new NpgsqlConnectionStringBuilder();
        var scheme = Schemes.FirstOrDefault(s => url.StartsWith(s, StringComparison.OrdinalIgnoreCase));
        if (scheme is not null)
        {
            ApplyUri(builder, url[scheme.Length..]);
        }
        else
        {
            try
            {
                builder.ConnectionString = url;
            }
            catch (ArgumentException e)
            {
                throw new SettingsException("Database URL is neither a postgresql:// URL nor a valid Npgsql connection string", e);
            }
        }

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

    private static void ApplyUri(NpgsqlConnectionStringBuilder builder, string rest)
    {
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

        var at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            var userInfo = authority[..at];
            authority = authority[(at + 1)..];
            var colon = userInfo.IndexOf(':');
            builder.Username = Uri.UnescapeDataString(colon >= 0 ? userInfo[..colon] : userInfo);
            if (colon >= 0)
            {
                builder.Password = Uri.UnescapeDataString(userInfo[(colon + 1)..]);
            }
        }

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

        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var key = Uri.UnescapeDataString(eq >= 0 ? pair[..eq] : pair);
            var value = eq >= 0 ? Uri.UnescapeDataString(pair[(eq + 1)..]) : string.Empty;
            ApplyParameter(builder, key, value);
        }
    }

    private static (string Host, int? Port) SplitHostPort(string part)
    {
        if (part.StartsWith('['))
        {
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
            case "sslmode":
                builder.SslMode = value.ToLowerInvariant() switch
                {
                    "disable" => SslMode.Disable,
                    "allow" => SslMode.Allow,
                    "prefer" => SslMode.Prefer,
                    "require" => SslMode.Require,
                    "verify-ca" => SslMode.VerifyCA,
                    "verify-full" => SslMode.VerifyFull,
                    _ => throw new SettingsException("Database URL contains an unsupported sslmode"),
                };
                break;
            case "application_name":
                builder.ApplicationName = value;
                break;
            case "search_path":
                builder.SearchPath = value;
                break;
            case "connect_timeout":
                if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
                {
                    builder.Timeout = seconds;
                }
                break;
        }
    }
}
