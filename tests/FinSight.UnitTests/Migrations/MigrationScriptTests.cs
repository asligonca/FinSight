using FinSight.Api.Startup;
using FinSight.SharedKernel.Migrations;

namespace FinSight.UnitTests.Migrations;

public class MigrationScriptTests
{
    [Fact]
    public void LoadEmbedded_apiAssembly_returnsAllMigrationsInVersionOrder()
    {
        var scripts = MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly);

        scripts.Select(s => s.Version).Should().Equal("1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12");
        scripts.Select(s => s.Script).Should().Equal(
            "0001_create_users.sql",
            "0002_create_user_identities.sql",
            "0003_create_email_verification_tokens.sql",
            "0004_add_pending_email_to_users.sql",
            "0005_create_refresh_tokens.sql",
            "0006_create_categories.sql",
            "0007_create_transactions.sql",
            "0008_add_transaction_imports.sql",
            "0009_add_finance_integrity.sql", "0010_create_budgets.sql",
            "0011_add_budget_integrity.sql", "0012_create_cards.sql");
        scripts.Select(s => s.Description).Should().Equal(
            "create users", "create user identities", "create email verification tokens", "add pending email to users", "create refresh tokens",
            "create categories", "create transactions", "add transaction imports", "add finance integrity", "create budgets", "add budget integrity", "create cards");
    }

    [Theory]
    [InlineData("0001_create_users.sql", "1", "create users")]
    [InlineData("0021_add_col.sql", "21", "add col")]
    [InlineData("10_x.sql", "10", "x")]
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
    [InlineData("_x.sql")]
    [InlineData("0001_x.txt")]
    [InlineData("0001.sql")]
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
