using System.Text.Json;
using FinSight.Modules.Budget.Controllers;
using FinSight.Modules.Budget.Dtos;
using FinSight.Modules.Budget.Exceptions;
using FinSight.SharedKernel.Text;

namespace FinSight.UnitTests.Budget;

public class BudgetRequestParserTests
{
    private readonly BudgetRequestParser _parser = new();

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private IReadOnlyDictionary<string, List<string>> CreateErrors(string json)
    {
        try
        {
            _parser.ParseCreate(Json(json));
        }
        catch (BudgetValidationException e)
        {
            return e.Errors;
        }
        throw new InvalidOperationException("Expected a validation error");
    }

    [Theory]
    [InlineData("{\"month\":\"2026-12\",\"categoryId\":5,\"amount\":1250.5}")]
    [InlineData("{\"month\":\"2026-12\",\"categoryId\":\"5\",\"amount\":\"1250.50\"}")]
    public void Create_validBody_isParsed(string json)
    {
        _parser.ParseCreate(Json(json)).Should().Be(new NewBudget(new YearMonth(2026, 12), 5, 1250.5m));
    }

    [Fact]
    public void Create_emptyBody_reportsEveryRequiredField()
    {
        var errors = CreateErrors("{}");

        errors["month"].Should().Equal("Month is required");
        errors["categoryId"].Should().Equal("Category is required");
        errors["amount"].Should().Equal("Amount is required");
    }

    [Theory]
    [InlineData("0", "Amount must be greater than 0")]
    [InlineData("-5", "Amount must be greater than 0")]
    [InlineData("1.234", "Amount can have at most 2 decimal places")]
    [InlineData("1000000000000", "Amount is too large")]
    [InlineData("1e40", "Amount is too large")]
    [InlineData("\"1,5\"", "Amount must be a number")]
    [InlineData("\"\"", "Amount must be a number")]
    [InlineData("true", "Amount must be a number")]
    public void Create_invalidAmount_isRejected(string amount, string message)
    {
        CreateErrors($"{{\"month\":\"2026-12\",\"categoryId\":5,\"amount\":{amount}}}")["amount"].Should().Equal(message);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("2026-1")]
    [InlineData("2026-12-01")]
    [InlineData("1899-12")]
    [InlineData("2101-01")]
    [InlineData("abc")]
    public void Month_invalid_isRejected(string month)
    {
        var act = () => _parser.ParseMonth(month);

        act.Should().Throw<BudgetValidationException>();
    }

    [Fact]
    public void AmountChange_unknownField_isRejected()
    {
        var act = () => _parser.ParseAmountChange(Json("{\"amount\":5,\"month\":\"2026-12\"}"));

        act.Should().Throw<BudgetValidationException>();
    }

    [Fact]
    public void Copy_validBody_isParsed()
    {
        _parser.ParseCopy(Json("{\"from\":\"2026-11\",\"to\":\"2026-12\"}"))
            .Should().Be(new BudgetCopy(new YearMonth(2026, 11), new YearMonth(2026, 12)));
    }
}
