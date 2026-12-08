using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;
using Npgsql;

namespace FinSight.UnitTests.Configuration;

// Java application.properties'teki her finsight.* / spring.* anahtarının env adı ve varsayılanı
public class FinSightSettingsTests
{
    private static FinSightSettings Load(Dictionary<string, string>? env = null, IReadOnlyDictionary<string, string>? dotEnv = null)
        => FinSightSettings.Load(TestSettings.Reader(env ?? TestSettings.Minimal(), dotEnv));

    [Fact]
    public void Load_onlyRequiredSettings_usesJavaDefaults()
    {
        var s = Load();

        s.Server.Port.Should().Be(8080);
        s.Jwt.Secret.Should().Be(TestSettings.ValidJwtSecret);
        s.Jwt.AccessTokenTtl.Should().Be(TimeSpan.FromMinutes(5));
        s.EmailVerification.TokenTtl.Should().Be(TimeSpan.FromHours(24));
        s.EmailVerification.ResendCooldown.Should().Be(TimeSpan.FromSeconds(60));
        s.Mail.Host.Should().Be("localhost");
        s.Mail.Port.Should().Be(1025);
        s.Mail.Username.Should().BeEmpty();
        s.Mail.Password.Should().BeEmpty();
        s.Mail.SmtpAuth.Should().BeFalse();
        s.Mail.SmtpStartTls.Should().BeFalse();
        s.Mail.From.Should().Be("no-reply@finsight.local");
        s.Mail.FromName.Should().Be("FinSight");
        s.App.BaseUrl.Should().Be("http://localhost:8080");
        s.Account.DeletionGrace.Should().Be(TimeSpan.FromDays(30));
        s.Account.PurgeCron.Should().Be("0 0 3 * * *");
        s.Account.UnverifiedTtl.Should().Be(TimeSpan.FromDays(7));
        s.RefreshToken.Ttl.Should().Be(TimeSpan.FromDays(14));
        s.RefreshToken.AbsoluteTtl.Should().Be(TimeSpan.FromDays(30));
        s.RefreshToken.CleanupCron.Should().Be("0 30 3 * * *");
        s.RefreshCookie.Secure.Should().BeTrue();
        s.RefreshCookie.SameSite.Should().Be("Strict");
        s.Google.ClientId.Should().BeEmpty();
        s.Google.JwkSetUri.Should().Be("https://www.googleapis.com/oauth2/v3/certs");
        s.Database.Migrate.Should().BeTrue();
        s.Database.SchemaValidate.Should().BeFalse();

        var db = new NpgsqlConnectionStringBuilder(s.Database.ConnectionString);
        db.Host.Should().Be("localhost");
        db.Port.Should().Be(5432);
        db.Database.Should().Be("finsight");
        db.Username.Should().Be("postgres");
        db.Password.Should().Be("pw");
    }

    [Fact]
    public void Load_everyEnvironmentVariable_overridesItsDefault()
    {
        var env = TestSettings.Minimal();
        env["SERVER_PORT"] = "9090";
        env["JWT_ACCESS_TOKEN_TTL"] = "PT10M";
        env["EMAIL_VERIFICATION_TOKEN_TTL"] = "2h";
        env["EMAIL_VERIFICATION_RESEND_COOLDOWN"] = "30000";
        env["MAIL_HOST"] = "smtp.example.com";
        env["MAIL_PORT"] = "587";
        env["MAIL_USERNAME"] = "mailer";
        env["MAIL_PASSWORD"] = "mail-pw";
        env["MAIL_SMTP_AUTH"] = "true";
        env["MAIL_SMTP_STARTTLS"] = "TRUE";
        env["MAIL_FROM"] = "hi@finsight.io";
        env["MAIL_FROM_NAME"] = "Fin Sight";
        env["APP_BASE_URL"] = "https://app.finsight.io";
        env["ACCOUNT_DELETION_GRACE"] = "7d";
        env["ACCOUNT_PURGE_CRON"] = "-";
        env["ACCOUNT_UNVERIFIED_TTL"] = "2d";
        env["REFRESH_TOKEN_TTL"] = "1d";
        env["REFRESH_TOKEN_ABSOLUTE_TTL"] = "10d";
        env["REFRESH_TOKEN_CLEANUP_CRON"] = "0 0 * * * *";
        env["REFRESH_COOKIE_SECURE"] = "false";
        env["REFRESH_COOKIE_SAME_SITE"] = "Lax";
        env["GOOGLE_CLIENT_ID"] = "client-123";
        env["GOOGLE_JWK_SET_URI"] = "https://keys.example.com/certs";
        env["FINSIGHT_SCHEMA_VALIDATE"] = "true";
        env["FINSIGHT_MIGRATE"] = "false";

        var s = Load(env);

        s.Server.Port.Should().Be(9090);
        s.Jwt.AccessTokenTtl.Should().Be(TimeSpan.FromMinutes(10));
        s.EmailVerification.TokenTtl.Should().Be(TimeSpan.FromHours(2));
        s.EmailVerification.ResendCooldown.Should().Be(TimeSpan.FromSeconds(30));
        s.Mail.Host.Should().Be("smtp.example.com");
        s.Mail.Port.Should().Be(587);
        s.Mail.Username.Should().Be("mailer");
        s.Mail.Password.Should().Be("mail-pw");
        s.Mail.SmtpAuth.Should().BeTrue();
        s.Mail.SmtpStartTls.Should().BeTrue();
        s.Mail.From.Should().Be("hi@finsight.io");
        s.Mail.FromName.Should().Be("Fin Sight");
        s.App.BaseUrl.Should().Be("https://app.finsight.io");
        s.Account.DeletionGrace.Should().Be(TimeSpan.FromDays(7));
        s.Account.PurgeCron.Should().Be("-");
        s.Account.UnverifiedTtl.Should().Be(TimeSpan.FromDays(2));
        s.RefreshToken.Ttl.Should().Be(TimeSpan.FromDays(1));
        s.RefreshToken.AbsoluteTtl.Should().Be(TimeSpan.FromDays(10));
        s.RefreshToken.CleanupCron.Should().Be("0 0 * * * *");
        s.RefreshCookie.Secure.Should().BeFalse();
        s.RefreshCookie.SameSite.Should().Be("Lax");
        s.Google.ClientId.Should().Be("client-123");
        s.Google.JwkSetUri.Should().Be("https://keys.example.com/certs");
        s.Database.SchemaValidate.Should().BeTrue();
        s.Database.Migrate.Should().BeFalse();
    }

    [Fact]
    public void Load_definedButEmptyVariable_winsOverDefault()
    {
        // ${MAIL_FROM:default}: değişken boş olarak tanımlıysa Spring boş değeri kullanır
        var env = TestSettings.Minimal();
        env["MAIL_FROM"] = "";

        Load(env).Mail.From.Should().BeEmpty();
    }

    [Fact]
    public void Load_jwtSecretMissing_throwsWithoutLeakingOtherSecrets()
    {
        var env = new Dictionary<string, string> { ["DB_PASSWORD"] = "super-secret-db-pw" };

        var act = () => Load(env);

        act.Should().Throw<SettingsException>().Which.Message.Should().Contain("JWT_SECRET").And.NotContain("super-secret-db-pw");
    }

    [Fact]
    public void Load_dbPasswordMissing_throws()
    {
        var env = new Dictionary<string, string> { ["JWT_SECRET"] = TestSettings.ValidJwtSecret };

        var act = () => Load(env);

        act.Should().Throw<SettingsException>().Which.Message.Should().Contain("DB_PASSWORD").And.NotContain(TestSettings.ValidJwtSecret);
    }

    [Fact]
    public void Load_dbUrlAndCredentialVariables_buildNpgsqlConnectionString()
    {
        var env = TestSettings.Minimal();
        env["DB_URL"] = "jdbc:postgresql://db:6000/other";
        env["DB_USERNAME"] = "app";
        env["DB_PASSWORD"] = "app-pw";

        var db = new NpgsqlConnectionStringBuilder(Load(env).Database.ConnectionString);

        db.Host.Should().Be("db");
        db.Port.Should().Be(6000);
        db.Database.Should().Be("other");
        db.Username.Should().Be("app");
        db.Password.Should().Be("app-pw");
    }

    [Fact]
    public void Load_springDatasourceVariables_takePrecedenceOverDbVariables()
    {
        // Spring ilişkili bağlama: SPRING_DATASOURCE_URL ortam değişkeni application.properties'teki ${DB_URL}'yi ezer
        var env = TestSettings.Minimal();
        env["DB_URL"] = "jdbc:postgresql://ignored:1/ignored";
        env["SPRING_DATASOURCE_URL"] = "jdbc:postgresql://spring:7000/springdb";
        env["SPRING_DATASOURCE_USERNAME"] = "spring-user";
        env["SPRING_DATASOURCE_PASSWORD"] = "spring-pw";

        var db = new NpgsqlConnectionStringBuilder(Load(env).Database.ConnectionString);

        db.Host.Should().Be("spring");
        db.Database.Should().Be("springdb");
        db.Username.Should().Be("spring-user");
        db.Password.Should().Be("spring-pw");
    }

    [Fact]
    public void Load_springDatasourcePasswordOnly_satisfiesRequiredDbPassword()
    {
        var env = new Dictionary<string, string>
        {
            ["JWT_SECRET"] = TestSettings.ValidJwtSecret,
            ["SPRING_DATASOURCE_PASSWORD"] = "pw",
        };

        var act = () => Load(env);

        act.Should().NotThrow();
    }

    [Fact]
    public void Load_dotEnvIsLowestPriority()
    {
        var env = new Dictionary<string, string> { ["DB_PASSWORD"] = "from-env" };
        var dotEnv = new Dictionary<string, string>
        {
            ["JWT_SECRET"] = TestSettings.ValidJwtSecret,
            ["DB_PASSWORD"] = "from-file",
            ["MAIL_HOST"] = "file-host",
        };

        var s = Load(env, dotEnv);

        new NpgsqlConnectionStringBuilder(s.Database.ConnectionString).Password.Should().Be("from-env");
        s.Mail.Host.Should().Be("file-host");
    }

    [Theory]
    [InlineData("SERVER_PORT", "abc")]
    [InlineData("MAIL_PORT", "1.5")]
    [InlineData("JWT_ACCESS_TOKEN_TTL", "soon")]
    [InlineData("REFRESH_COOKIE_SECURE", "nope")]
    public void Load_malformedValue_throwsSettingsExceptionNamingTheSetting(string name, string value)
    {
        var env = TestSettings.Minimal();
        env[name] = value;

        var act = () => Load(env);

        act.Should().Throw<SettingsException>().Which.Message.Should().Contain(name);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("on", true)]
    [InlineData("YES", true)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("off", false)]
    [InlineData("No", false)]
    [InlineData("0", false)]
    public void Load_booleanSpellings_matchSpringConverter(string raw, bool expected)
    {
        var env = TestSettings.Minimal();
        env["REFRESH_COOKIE_SECURE"] = raw;

        Load(env).RefreshCookie.Secure.Should().Be(expected);
    }

    // Java'da bu iki değer Spring'in boolean dönüşümünden geçmez: ham dize mail.smtp.* özelliği olur ve JavaMail PropUtil
    // (varsayılan false) YALNIZ "true"yu (büyük/küçük harf duyarsız, trim'siz) doğru sayar; başka her değer sessizce false'tur
    [Theory]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    [InlineData("", false)]
    [InlineData("yes", false)]
    [InlineData("1", false)]
    [InlineData("on", false)]
    [InlineData("maybe", false)]
    [InlineData(" true", false)]
    [InlineData("true ", false)]
    public void Load_smtpFlags_followJavaMailOnlyLiteralTrueIsTrue_neverThrow(string raw, bool expected)
    {
        var env = TestSettings.Minimal();
        env["MAIL_SMTP_AUTH"] = raw;
        env["MAIL_SMTP_STARTTLS"] = raw;

        var mail = Load(env).Mail;

        mail.SmtpAuth.Should().Be(expected);
        mail.SmtpStartTls.Should().Be(expected);
    }

    [Fact]
    public void ToString_neverContainsSecrets()
    {
        var env = TestSettings.Minimal();
        env["DB_PASSWORD"] = "hunter2-db";
        env["MAIL_PASSWORD"] = "hunter2-mail";
        var s = Load(env);

        var text = string.Join(" | ", s.ToString(), s.Jwt.ToString(), s.Database.ToString(), s.Database.RedactedConnectionString, s.Mail.ToString());

        text.Should().NotContain("hunter2").And.NotContain(TestSettings.ValidJwtSecret);
        s.Database.RedactedConnectionString.Should().Contain("***");
    }

    [Theory]
    [InlineData("%%%not-base64%%%")]
    [InlineData("YWJj")]   // 3 bayt: HS256 için zayıf
    [InlineData("")]
    public void GetSecretBytes_badOrWeakSecret_throwsWithoutEchoingIt(string secret)
    {
        var options = new JwtOptions { Secret = secret };

        var act = options.GetSecretBytes;

        var ex = act.Should().Throw<SettingsException>().Which;
        if (secret.Length > 0)
        {
            ex.Message.Should().NotContain(secret);
        }
    }

    [Fact]
    public void GetSecretBytes_validSecret_returnsDecodedBytes()
    {
        new JwtOptions { Secret = TestSettings.ValidJwtSecret }.GetSecretBytes().Length.Should().BeGreaterThanOrEqualTo(32);
    }
}
