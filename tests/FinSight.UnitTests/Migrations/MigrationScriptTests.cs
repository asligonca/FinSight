using FinSight.Api.Startup;
using FinSight.SharedKernel.Migrations;

namespace FinSight.UnitTests.Migrations;

public class MigrationScriptTests
{
    [Fact]
    public void LoadEmbedded_apiAssembly_returnsV1ToV5InVersionOrder()
    {
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);

        scripts.Select(s => s.Version).Should().Equal("1", "2", "3", "4", "5");
        scripts.Select(s => s.Script).Should().Equal(
            "V1__create_users.sql",
            "V2__create_user_identities.sql",
            "V3__create_email_verification_tokens.sql",
            "V4__add_pending_email_to_users.sql",
            "V5__create_refresh_tokens.sql");
        scripts.Select(s => s.Description).Should().Equal(
            "create users", "create user identities", "create email verification tokens", "add pending email to users", "create refresh tokens");
    }

    [Fact]
    public void LoadEmbedded_contentIsByteForByteJavaSource()
    {
        // Java kaynağı bu makinede varsa gömülü baytlar onunla AYNI olmalı; yoksa checksum testleri (bağımsız sabitler) aynı güvenceyi verir
        const string javaDir = "/opt/java-src/abc/src/main/resources/db/migration";
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);

        foreach (var script in scripts)
        {
            var javaFile = Path.Combine(javaDir, script.Script);
            if (File.Exists(javaFile))
            {
                script.Content.Should().Equal(File.ReadAllBytes(javaFile), because: script.Script);
            }
        }
        scripts.Should().HaveCount(5);
    }

    [Theory]
    [InlineData("V1__create_users.sql", "1", "create users")]
    [InlineData("V2_1__add_col.sql", "2.1", "add col")]
    [InlineData("V10__x.sql", "10", "x")]
    public void Create_validName_parsesVersionAndDescription(string name, string version, string description)
    {
        var script = MigrationScript.Create(name, "SELECT 1;");

        script.Version.Should().Be(version);
        script.Description.Should().Be(description);
        script.Script.Should().Be(name);
    }

    [Theory]
    [InlineData("create_users.sql")]
    [InlineData("V1_create.sql")]
    [InlineData("V__x.sql")]
    [InlineData("V1__x.txt")]
    [InlineData("R__repeatable.sql")]
    public void Create_invalidName_throws(string name)
    {
        var act = () => MigrationScript.Create(name, "SELECT 1;");

        act.Should().Throw<MigrationException>();
    }

    [Theory]
    [InlineData("2", "10", -1)]
    [InlineData("10", "2", 1)]
    [InlineData("1", "1.1", -1)]
    [InlineData("1.0", "1", 0)]
    [InlineData("3", "3", 0)]
    public void CompareVersions_isNumericNotLexicographic(string a, string b, int sign)
    {
        Math.Sign(MigrationScript.CompareVersions(a, b)).Should().Be(sign);
    }
}
