using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Entities;

namespace FinSight.UnitTests.Finance;

public class TransactionTests
{
    private static readonly DateOnly Day = new(2026, 5, 17);

    private static Transaction NewTransaction(decimal amount = 125.50m, string? description = "Market") =>
        Transaction.Create(1, 10, CategoryType.EXPENSE, amount, Day, description);

    [Fact]
    public void Create_validArguments_setsAllFields()
    {
        var transaction = Transaction.Create(7, 10, CategoryType.INCOME, 1234.56m, Day, "Maaş");

        transaction.UserId.Should().Be(7);
        transaction.CategoryId.Should().Be(10);
        transaction.Type.Should().Be(CategoryType.INCOME);
        transaction.Amount.Should().Be(1234.56m);
        transaction.OccurredOn.Should().Be(Day);
        transaction.Description.Should().Be("Maaş");
    }

    [Fact]
    public void Create_nullDescription_isAccepted()
    {
        var transaction = NewTransaction(description: null);

        transaction.Description.Should().BeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-0.01)]
    public void Create_nonPositiveAmount_throwsArgumentOutOfRangeException(double amount)
    {
        var act = () => NewTransaction((decimal)amount);

        act.Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("amount");
    }

    [Fact]
    public void Create_amountAboveMax_throwsArgumentOutOfRangeException()
    {
        var act = () => NewTransaction(FinanceLimits.MaxAmount + 0.01m);

        act.Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("amount");
    }

    [Fact]
    public void Create_amountEqualToMax_isAccepted()
    {
        var transaction = NewTransaction(FinanceLimits.MaxAmount);

        transaction.Amount.Should().Be(FinanceLimits.MaxAmount);
    }

    [Fact]
    public void Create_amountWithThreeDecimals_throwsArgumentException()
    {
        var act = () => NewTransaction(1.234m);

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("amount");
    }

    [Fact]
    public void Create_amountWithTrailingZeroThirdDecimal_isAccepted()
    {
        var transaction = NewTransaction(1.230m);

        transaction.Amount.Should().Be(1.23m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Create_nonPositiveCategoryId_throwsArgumentOutOfRangeException(long categoryId)
    {
        var act = () => Transaction.Create(1, categoryId, CategoryType.EXPENSE, 10m, Day, null);

        act.Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("categoryId");
    }

    [Fact]
    public void Create_descriptionOfMaxLength_isAccepted()
    {
        var transaction = NewTransaction(description: new string('x', FinanceLimits.DescriptionMax));

        transaction.Description.Should().HaveLength(FinanceLimits.DescriptionMax);
    }

    [Fact]
    public void Create_descriptionLongerThanMax_throwsArgumentException()
    {
        var act = () => NewTransaction(description: new string('x', FinanceLimits.DescriptionMax + 1));

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("description");
    }

    [Fact]
    public void ChangeAmount_valid_replacesAmount()
    {
        var transaction = NewTransaction();

        transaction.ChangeAmount(99.99m);

        transaction.Amount.Should().Be(99.99m);
    }

    [Fact]
    public void ChangeAmount_zero_throwsAndKeepsPreviousAmount()
    {
        var transaction = NewTransaction();

        var act = () => transaction.ChangeAmount(0m);

        act.Should().Throw<ArgumentOutOfRangeException>();
        transaction.Amount.Should().Be(125.50m);
    }

    [Fact]
    public void ChangeDate_anyDate_replacesDate()
    {
        var transaction = NewTransaction();

        transaction.ChangeDate(new DateOnly(2025, 1, 31));

        transaction.OccurredOn.Should().Be(new DateOnly(2025, 1, 31));
    }

    [Fact]
    public void ChangeDescription_null_clearsDescription()
    {
        var transaction = NewTransaction();

        transaction.ChangeDescription(null);

        transaction.Description.Should().BeNull();
    }

    [Fact]
    public void ChangeDescription_tooLong_throwsAndKeepsPreviousDescription()
    {
        var transaction = NewTransaction();

        var act = () => transaction.ChangeDescription(new string('x', FinanceLimits.DescriptionMax + 1));

        act.Should().Throw<ArgumentException>();
        transaction.Description.Should().Be("Market");
    }

    [Fact]
    public void MoveTo_validCategory_changesCategoryAndType()
    {
        var transaction = NewTransaction();

        transaction.MoveTo(20, CategoryType.INCOME);

        transaction.CategoryId.Should().Be(20);
        transaction.Type.Should().Be(CategoryType.INCOME);
    }

    [Fact]
    public void MoveTo_nonPositiveCategoryId_throwsAndKeepsPreviousCategory()
    {
        var transaction = NewTransaction();

        var act = () => transaction.MoveTo(0, CategoryType.INCOME);

        act.Should().Throw<ArgumentOutOfRangeException>();
        transaction.CategoryId.Should().Be(10);
        transaction.Type.Should().Be(CategoryType.EXPENSE);
    }
}
