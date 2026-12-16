using System.Text.Json;
using FinSight.Modules.Finance.Controllers;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Finance;

public class TransactionRequestParserTests
{
    private readonly TransactionRequestParser _parser = new(TestClock.Create(new DateTimeOffset(2026, 5, 17, 23, 30, 0, TimeSpan.Zero)));

    private static JsonElement Raw(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string Body(string amount = "10.5", string occurredOn = "\"2026-05-17\"", string type = "\"EXPENSE\"", string categoryId = "7", string? description = null)
        => "{\"type\":" + type + ",\"amount\":" + amount + ",\"occurredOn\":" + occurredOn + ",\"categoryId\":" + categoryId
           + (description is null ? "" : ",\"description\":" + description) + "}";

    private static IReadOnlyDictionary<string, List<string>> ErrorsOf(Action act)
        => act.Should().Throw<TransactionValidationException>().Which.Errors;

    private IReadOnlyDictionary<string, List<string>> CreateErrors(string json) => ErrorsOf(() => _parser.ParseCreate(Raw(json)));

    private IReadOnlyDictionary<string, List<string>> QueryErrors(
        string? from = null, string? to = null, string? type = null, string? categoryId = null, string? q = null, string? page = null, string? pageSize = null)
        => ErrorsOf(() => _parser.ParseListQuery(from, to, type, categoryId, q, page, pageSize));

    [Fact]
    public void ParseCreate_validBody_returnsCommand()
    {
        var result = _parser.ParseCreate(Raw(Body(description: "\"  Market alışverişi  \"")));

        result.Should().Be(new NewTransaction(CategoryType.EXPENSE, 10.5m, new DateOnly(2026, 5, 17), 7, "Market alışverişi"));
    }

    [Fact]
    public void ParseCreate_emptyObject_reportsEveryRequiredField()
    {
        var errors = CreateErrors("{}");

        errors["type"].Should().Equal("Type is required");
        errors["amount"].Should().Equal("Amount is required");
        errors["occurredOn"].Should().Equal("Date is required");
        errors["categoryId"].Should().Equal("Category is required");
    }

    [Fact]
    public void ParseCreate_nullFields_areRequiredErrors()
    {
        var errors = CreateErrors("{\"type\":null,\"amount\":null,\"occurredOn\":null,\"categoryId\":null}");

        errors["type"].Should().Equal("Type is required");
        errors["amount"].Should().Equal("Amount is required");
        errors["occurredOn"].Should().Equal("Date is required");
        errors["categoryId"].Should().Equal("Category is required");
    }

    [Fact]
    public void ParseCreate_unknownField_isRejected()
    {
        CreateErrors(Body().TrimEnd('}') + ",\"source\":\"x\"}")["source"].Should().Equal("Field is unknown or cannot be updated here");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.00")]
    [InlineData("-5")]
    [InlineData("\"-5\"")]
    [InlineData("\"0\"")]
    public void ParseCreate_amountNotPositive_isRejected(string amount)
    {
        CreateErrors(Body(amount))["amount"].Should().Equal("Amount must be greater than 0");
    }

    [Theory]
    [InlineData("10.123")]
    [InlineData("\"10.123\"")]
    [InlineData("0.001")]
    public void ParseCreate_amountWithThreeDecimals_isRejected(string amount)
    {
        CreateErrors(Body(amount))["amount"].Should().Equal("Amount can have at most 2 decimal places");
    }

    [Theory]
    [InlineData("1000000000000")]
    [InlineData("\"1000000000000.00\"")]
    [InlineData("1e40")]
    [InlineData("\"99999999999999999999999999999999\"")]
    public void ParseCreate_amountAboveMaximum_reportsTooLarge(string amount)
    {
        CreateErrors(Body(amount))["amount"].Should().Equal("Amount is too large");
    }

    [Theory]
    [InlineData("\"abc\"")]
    [InlineData("\"1,5\"")]
    [InlineData("\"\"")]
    [InlineData("true")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void ParseCreate_amountNotANumber_isRejected(string amount)
    {
        CreateErrors(Body(amount))["amount"].Should().Equal("Amount must be a number");
    }

    [Theory]
    [InlineData("10", 10)]
    [InlineData("10.5", 10.5)]
    [InlineData("\"1234.56\"", 1234.56)]
    [InlineData("\"10.500\"", 10.5)]
    [InlineData("0.01", 0.01)]
    [InlineData("999999999999.99", 999_999_999_999.99)]
    public void ParseCreate_validAmounts_areAccepted(string amount, double expected)
    {
        _parser.ParseCreate(Raw(Body(amount))).Amount.Should().Be((decimal)expected);
    }

    [Theory]
    [InlineData("\"2026/05/17\"")]
    [InlineData("\"17-05-2026\"")]
    [InlineData("\"2026-5-7\"")]
    [InlineData("\"2026-02-30\"")]
    [InlineData("\"2026-05-17T10:00:00\"")]
    [InlineData("20260517")]
    [InlineData("\"\"")]
    public void ParseCreate_badDateFormat_isRejected(string date)
    {
        CreateErrors(Body(occurredOn: date))["occurredOn"].Should().Equal("Date must be in YYYY-MM-DD format");
    }

    [Fact]
    public void ParseCreate_dateBefore1900_isRejected()
    {
        CreateErrors(Body(occurredOn: "\"1899-12-31\""))["occurredOn"].Should().Equal("Date must be on or after 1900-01-01");
    }

    [Fact]
    public void ParseCreate_dateOn1900_isAccepted()
    {
        _parser.ParseCreate(Raw(Body(occurredOn: "\"1900-01-01\""))).OccurredOn.Should().Be(new DateOnly(1900, 1, 1));
    }

    [Fact]
    public void ParseCreate_dateOneYearAhead_isAccepted()
    {
        _parser.ParseCreate(Raw(Body(occurredOn: "\"2027-05-17\""))).OccurredOn.Should().Be(new DateOnly(2027, 5, 17));
    }

    [Fact]
    public void ParseCreate_dateOneYearAndADayAhead_isRejected()
    {
        CreateErrors(Body(occurredOn: "\"2027-05-18\""))["occurredOn"].Should().Equal("Date can be at most one year in the future");
    }

    [Theory]
    [InlineData("\"income\"", "Type must be INCOME or EXPENSE")]
    [InlineData("\"OTHER\"", "Type must be INCOME or EXPENSE")]
    [InlineData("5", "Must be a string")]
    [InlineData("\"  \"", "Type is required")]
    public void ParseCreate_badType_isRejected(string type, string message)
    {
        CreateErrors(Body(type: type))["type"].Should().Equal(message);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("\"abc\"")]
    [InlineData("true")]
    public void ParseCreate_badCategoryId_isRejected(string categoryId)
    {
        CreateErrors(Body(categoryId: categoryId))["categoryId"].Should().Equal("Must be a positive integer");
    }

    [Fact]
    public void ParseCreate_categoryIdAsString_isAccepted()
    {
        _parser.ParseCreate(Raw(Body(categoryId: "\"12\""))).CategoryId.Should().Be(12);
    }

    [Fact]
    public void ParseCreate_description200_isAccepted()
    {
        _parser.ParseCreate(Raw(Body(description: "\"" + new string('a', 200) + "\""))).Description.Should().HaveLength(200);
    }

    [Fact]
    public void ParseCreate_description201_isRejected()
    {
        CreateErrors(Body(description: "\"" + new string('a', 201) + "\""))["description"].Should().Equal("Description must be at most 200 characters");
    }

    [Theory]
    [InlineData("\"   \"")]
    [InlineData("\"\"")]
    [InlineData("null")]
    public void ParseCreate_blankDescription_becomesNull(string description)
    {
        _parser.ParseCreate(Raw(Body(description: description))).Description.Should().BeNull();
    }

    [Fact]
    public void ParseCreate_nonStringDescription_isRejected()
    {
        CreateErrors(Body(description: "5"))["description"].Should().Equal("Must be a string");
    }

    [Fact]
    public void ParseCreate_collectsAllErrorsTogether()
    {
        var errors = CreateErrors("{\"type\":\"X\",\"amount\":-1,\"occurredOn\":\"nope\",\"categoryId\":0}");

        errors.Keys.Should().BeEquivalentTo("type", "amount", "occurredOn", "categoryId");
    }

    [Fact]
    public void ParseCreate_bodyNotAnObject_throwsJsonException()
    {
        var act = () => _parser.ParseCreate(Raw("[]"));

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void ParseUpdate_emptyObject_reportsBodyError()
    {
        ErrorsOf(() => _parser.ParseUpdate(Raw("{}")))["body"].Should().Equal("At least one field is required");
    }

    [Fact]
    public void ParseUpdate_onlySentFieldsAreSet()
    {
        var result = _parser.ParseUpdate(Raw("{\"amount\":\"20.25\",\"description\":\"  \"}"));

        result.Amount.Should().Be(new TransactionUpdate.Change<decimal>(20.25m));
        result.Description.Should().Be(new TransactionUpdate.Change<string?>(null));
        result.Type.Should().BeNull();
        result.OccurredOn.Should().BeNull();
        result.CategoryId.Should().BeNull();
        result.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void ParseUpdate_allFields_areParsed()
    {
        var result = _parser.ParseUpdate(Raw("{\"type\":\"INCOME\",\"amount\":5,\"occurredOn\":\"2026-01-01\",\"categoryId\":3,\"description\":\"x\"}"));

        result.Type!.Value.Should().Be(CategoryType.INCOME);
        result.Amount!.Value.Should().Be(5m);
        result.OccurredOn!.Value.Should().Be(new DateOnly(2026, 1, 1));
        result.CategoryId!.Value.Should().Be(3);
        result.Description!.Value.Should().Be("x");
    }

    [Fact]
    public void ParseUpdate_invalidValues_reportFieldErrors()
    {
        var errors = ErrorsOf(() => _parser.ParseUpdate(Raw("{\"type\":null,\"amount\":0,\"occurredOn\":\"1899-12-31\",\"categoryId\":-1,\"source\":1}")));

        errors["type"].Should().Equal("Type is required");
        errors["amount"].Should().Equal("Amount must be greater than 0");
        errors["occurredOn"].Should().Equal("Date must be on or after 1900-01-01");
        errors["categoryId"].Should().Equal("Must be a positive integer");
        errors["source"].Should().Equal("Field is unknown or cannot be updated here");
    }

    [Fact]
    public void ParseListQuery_noParameters_usesDefaults()
    {
        var result = _parser.ParseListQuery(null, null, null, null, null, null, null);

        result.Should().Be(new TransactionListQuery());
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(20);
    }

    [Fact]
    public void ParseListQuery_allParameters_areParsed()
    {
        var result = _parser.ParseListQuery("2026-01-01", "2026-01-31", "INCOME", "5", "  kira  ", "3", "50");

        result.Should().Be(new TransactionListQuery(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), CategoryType.INCOME, 5, "kira", 3, 50));
    }

    [Fact]
    public void ParseListQuery_sameFromAndTo_isAccepted()
    {
        _parser.ParseListQuery("2026-01-01", "2026-01-01", null, null, null, null, null).From.Should().Be(new DateOnly(2026, 1, 1));
    }

    [Fact]
    public void ParseListQuery_fromAfterTo_isRejected()
    {
        QueryErrors(from: "2026-02-01", to: "2026-01-01")["from"].Should().Equal("Must be on or before 'to'");
    }

    [Fact]
    public void ParseListQuery_badDates_areRejected()
    {
        var errors = QueryErrors(from: "2026/01/01", to: "x");

        errors["from"].Should().Equal("Date must be in YYYY-MM-DD format");
        errors["to"].Should().Equal("Date must be in YYYY-MM-DD format");
    }

    [Theory]
    [InlineData("income")]
    [InlineData("")]
    [InlineData("OTHER")]
    public void ParseListQuery_badType_isRejected(string type)
    {
        QueryErrors(type: type)["type"].Should().Equal("Type must be INCOME or EXPENSE");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("")]
    public void ParseListQuery_badCategoryId_isRejected(string categoryId)
    {
        QueryErrors(categoryId: categoryId)["categoryId"].Should().Equal("Must be a positive integer");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("99999999999999999999")]
    public void ParseListQuery_badPage_isRejected(string page)
    {
        QueryErrors(page: page)["page"].Should().Equal("Page must be a positive integer");
    }

    [Fact]
    public void ParseListQuery_pageTooLargeForOffset_isRejected()
    {
        QueryErrors(page: "9999999999", pageSize: "100")["page"].Should().Equal("Page must be a positive integer");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("abc")]
    [InlineData("-5")]
    public void ParseListQuery_badPageSize_isRejected(string pageSize)
    {
        QueryErrors(pageSize: pageSize)["pageSize"].Should().Equal("Page size must be between 1 and 100");
    }

    [Theory]
    [InlineData("1")]
    [InlineData("100")]
    public void ParseListQuery_pageSizeBounds_areAccepted(string pageSize)
    {
        _parser.ParseListQuery(null, null, null, null, null, null, pageSize).PageSize.Should().Be(int.Parse(pageSize));
    }

    [Fact]
    public void ParseListQuery_searchOf100_isAccepted()
    {
        _parser.ParseListQuery(null, null, null, null, new string('a', 100), null, null).Search.Should().HaveLength(100);
    }

    [Fact]
    public void ParseListQuery_searchOf101_isRejected()
    {
        QueryErrors(q: new string('a', 101))["q"].Should().Equal("Search must be at most 100 characters");
    }

    [Fact]
    public void ParseListQuery_blankSearch_isIgnored()
    {
        _parser.ParseListQuery(null, null, null, null, "   ", null, null).Search.Should().BeNull();
    }

    [Fact]
    public void ParseListQuery_collectsAllErrorsTogether()
    {
        QueryErrors("x", "y", "z", "0", new string('a', 101), "0", "0").Keys.Should().BeEquivalentTo("from", "to", "type", "categoryId", "q", "page", "pageSize");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ParseSummaryMonth_missing_isRequired(string? month)
    {
        var errors = ErrorsOf(() => _parser.ParseSummaryMonth(month));

        errors["month"].Should().Equal("Month is required");
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("2026-00")]
    [InlineData("2026-1")]
    [InlineData("26-12")]
    [InlineData("1899-12")]
    [InlineData("2026-12-01")]
    [InlineData(" 2026-12")]
    [InlineData("2026-12\n")]
    [InlineData("abcd-ef")]
    public void ParseSummaryMonth_badFormat_isRejected(string month)
    {
        var errors = ErrorsOf(() => _parser.ParseSummaryMonth(month));

        errors["month"].Should().Equal("Month must be in YYYY-MM format");
    }

    [Theory]
    [InlineData("2026-12", 2026, 12)]
    [InlineData("2026-01", 2026, 1)]
    [InlineData("1900-01", 1900, 1)]
    [InlineData("9999-12", 9999, 12)]
    public void ParseSummaryMonth_valid_isParsed(string month, int year, int number)
    {
        _parser.ParseSummaryMonth(month).Should().Be(new SummaryMonth(year, number));
    }
}
