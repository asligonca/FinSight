using Npgsql;

namespace FinSight.SharedKernel.Configuration;

public sealed class JwtOptions
{
    public required string Secret { get; init; }

    public TimeSpan AccessTokenTtl { get; init; } = TimeSpan.FromMinutes(5);

    public byte[] GetSecretBytes()
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(Secret);
        }
        catch (FormatException e)
        {
            throw new SettingsException("JWT_SECRET must be a Base64-encoded value", e);
        }
        if (bytes.Length < 32)
        {
            throw new SettingsException("JWT_SECRET must decode to at least 32 bytes (256 bits) for HS256");
        }
        return bytes;
    }

    public override string ToString() => $"{nameof(JwtOptions)} {{ AccessTokenTtl = {AccessTokenTtl} }}";

    internal static JwtOptions FromSettings(SettingsReader s) => new()
    {
        Secret = s.Require("JWT_SECRET"),
        AccessTokenTtl = s.GetDuration("JWT_ACCESS_TOKEN_TTL", "5m"),
    };
}

public sealed class EmailVerificationOptions
{
    public TimeSpan TokenTtl { get; init; } = TimeSpan.FromHours(24);
    public TimeSpan ResendCooldown { get; init; } = TimeSpan.FromSeconds(60);

    internal static EmailVerificationOptions FromSettings(SettingsReader s) => new()
    {
        TokenTtl = s.GetDuration("EMAIL_VERIFICATION_TOKEN_TTL", "24h"),
        ResendCooldown = s.GetDuration("EMAIL_VERIFICATION_RESEND_COOLDOWN", "60s"),
    };
}

public sealed class MailOptions
{
    public string Host { get; init; } = "localhost";
    public int Port { get; init; } = 1025;
    public string Username { get; init; } = "";
    public string Password { get; init; } = "";
    public bool SmtpAuth { get; init; }
    public bool SmtpStartTls { get; init; }
    public string From { get; init; } = "no-reply@finsight.local";
    public string FromName { get; init; } = "FinSight";

    public override string ToString() => $"{nameof(MailOptions)} {{ Host = {Host}, Port = {Port}, From = {From} }}";

    internal static MailOptions FromSettings(SettingsReader s) => new()
    {
        Host = s.Get("MAIL_HOST", "localhost"),
        Port = s.GetInt("MAIL_PORT", 1025),
        Username = s.Get("MAIL_USERNAME", ""),
        Password = s.Get("MAIL_PASSWORD", ""),
        SmtpAuth = s.GetJavaMailBool("MAIL_SMTP_AUTH"),
        SmtpStartTls = s.GetJavaMailBool("MAIL_SMTP_STARTTLS"),
        From = s.Get("MAIL_FROM", "no-reply@finsight.local"),
        FromName = s.Get("MAIL_FROM_NAME", "FinSight"),
    };
}

public sealed class AppOptions
{
    public string BaseUrl { get; init; } = "http://localhost:8080";

    internal static AppOptions FromSettings(SettingsReader s) => new() { BaseUrl = s.Get("APP_BASE_URL", "http://localhost:8080") };
}

public sealed class AccountOptions
{
    public TimeSpan DeletionGrace { get; init; } = TimeSpan.FromDays(30);

    public TimeSpan UnverifiedTtl { get; init; } = TimeSpan.FromDays(7);

    public string PurgeCron { get; init; } = "0 0 3 * * *";

    internal static AccountOptions FromSettings(SettingsReader s) => new()
    {
        DeletionGrace = s.GetDuration("ACCOUNT_DELETION_GRACE", "30d"),
        UnverifiedTtl = s.GetDuration("ACCOUNT_UNVERIFIED_TTL", "7d"),
        PurgeCron = s.Get("ACCOUNT_PURGE_CRON", "0 0 3 * * *"),
    };
}

public sealed class RefreshTokenOptions
{
    public TimeSpan Ttl { get; init; } = TimeSpan.FromDays(14);
    public TimeSpan AbsoluteTtl { get; init; } = TimeSpan.FromDays(30);
    public string CleanupCron { get; init; } = "0 30 3 * * *";

    internal static RefreshTokenOptions FromSettings(SettingsReader s) => new()
    {
        Ttl = s.GetDuration("REFRESH_TOKEN_TTL", "14d"),
        AbsoluteTtl = s.GetDuration("REFRESH_TOKEN_ABSOLUTE_TTL", "30d"),
        CleanupCron = s.Get("REFRESH_TOKEN_CLEANUP_CRON", "0 30 3 * * *"),
    };
}

public sealed class RefreshCookieOptions
{
    public bool Secure { get; init; } = true;

    public string SameSite { get; init; } = "Strict";

    internal static RefreshCookieOptions FromSettings(SettingsReader s) => new()
    {
        Secure = s.GetBool("REFRESH_COOKIE_SECURE", true),
        SameSite = s.Get("REFRESH_COOKIE_SAME_SITE", "Strict"),
    };
}

public sealed class GoogleOptions
{
    public string ClientId { get; init; } = "";
    public string JwkSetUri { get; init; } = "https://www.googleapis.com/oauth2/v3/certs";

    internal static GoogleOptions FromSettings(SettingsReader s) => new()
    {
        ClientId = s.Get("GOOGLE_CLIENT_ID", ""),
        JwkSetUri = s.Get("GOOGLE_JWK_SET_URI", "https://www.googleapis.com/oauth2/v3/certs"),
    };
}

public sealed class ServerOptions
{
    public int Port { get; init; } = 8080;

    internal static ServerOptions FromSettings(SettingsReader s) => new() { Port = s.GetInt("SERVER_PORT", 8080) };
}

public sealed class DatabaseOptions
{
    public required string ConnectionString { get; init; }

    public bool Migrate { get; init; } = true;

    public bool SchemaValidate { get; init; }

    public string RedactedConnectionString
    {
        get
        {
            var b = new NpgsqlConnectionStringBuilder(ConnectionString);
            if (!string.IsNullOrEmpty(b.Password))
            {
                b.Password = "***";
            }
            return b.ConnectionString;
        }
    }

    public override string ToString() => $"{nameof(DatabaseOptions)} {{ {RedactedConnectionString} }}";

    internal static DatabaseOptions FromSettings(SettingsReader s)
    {
        var url = s.Get("SPRING_DATASOURCE_URL") ?? s.Get("DB_URL", "jdbc:postgresql://localhost:5432/finsight");
        var username = s.Get("SPRING_DATASOURCE_USERNAME") ?? s.Get("DB_USERNAME", "postgres");
        var password = s.Get("SPRING_DATASOURCE_PASSWORD") ?? s.Require("DB_PASSWORD");
        return new DatabaseOptions
        {
            ConnectionString = JdbcUrlConverter.ToNpgsql(url, username, password),
            Migrate = s.GetBool("FINSIGHT_MIGRATE", true),
            SchemaValidate = s.GetBool("FINSIGHT_SCHEMA_VALIDATE", false),
        };
    }
}

public sealed class FinSightSettings
{
    public required ServerOptions Server { get; init; }
    public required DatabaseOptions Database { get; init; }
    public required JwtOptions Jwt { get; init; }
    public required EmailVerificationOptions EmailVerification { get; init; }
    public required MailOptions Mail { get; init; }
    public required AppOptions App { get; init; }
    public required AccountOptions Account { get; init; }
    public required RefreshTokenOptions RefreshToken { get; init; }
    public required RefreshCookieOptions RefreshCookie { get; init; }
    public required GoogleOptions Google { get; init; }

    public static FinSightSettings Load(SettingsReader reader) => new()
    {
        Server = ServerOptions.FromSettings(reader),
        Database = DatabaseOptions.FromSettings(reader),
        Jwt = JwtOptions.FromSettings(reader),
        EmailVerification = EmailVerificationOptions.FromSettings(reader),
        Mail = MailOptions.FromSettings(reader),
        App = AppOptions.FromSettings(reader),
        Account = AccountOptions.FromSettings(reader),
        RefreshToken = RefreshTokenOptions.FromSettings(reader),
        RefreshCookie = RefreshCookieOptions.FromSettings(reader),
        Google = GoogleOptions.FromSettings(reader),
    };

    public override string ToString() => nameof(FinSightSettings);
}
