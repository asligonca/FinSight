using FinSight.Modules.Finance.Services.Import.Statements;

namespace FinSight.UnitTests.Finance.Import.Statements;

public class StatementAmountsTests
{
    [Theory]
    [InlineData("1,260.55", 1260.55)]
    [InlineData("918.50", 918.50)]
    [InlineData("1.260,55", 1260.55)]
    [InlineData("12,345,678.90", 12345678.90)]
    [InlineData("0,99", 0.99)]
    [InlineData("1260.55", 1260.55)]
    [InlineData("1260,55", 1260.55)]
    public void TryParse_readsBankAmounts(string text, decimal expected)
    {
        StatementAmounts.TryParse(text, out var amount).Should().BeTrue();
        amount.Should().Be(expected);
    }

    [Theory]
    [InlineData("24")]
    [InlineData("abc")]
    [InlineData("2/6")]
    [InlineData("1.260.55")]
    public void TryParse_rejectsOtherText(string text)
    {
        StatementAmounts.TryParse(text, out _).Should().BeFalse();
    }
}
