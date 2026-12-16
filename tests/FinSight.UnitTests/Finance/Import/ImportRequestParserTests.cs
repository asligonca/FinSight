using System.Text.Json;
using FinSight.Modules.Finance.Controllers;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Finance.Import;

public class ImportRequestParserTests
{
    private readonly ImportRequestParser _parser = new(new TransactionRequestParser(TestClock.Create(new DateTimeOffset(2026, 5, 17, 12, 0, 0, TimeSpan.Zero))));

    private static JsonElement Raw(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string Row(string line = "2", string type = "\"EXPENSE\"", string amount = "50.25", string date = "\"2026-05-17\"", string category = "7", string? description = "\"Market\"")
        => "{\"line\":" + line + ",\"type\":" + type + ",\"amount\":" + amount + ",\"occurredOn\":" + date + ",\"categoryId\":" + category
           + (description is null ? "" : ",\"description\":" + description) + "}";

    private static string Body(params string[] rows) => "{\"fileName\":\"ekstre.csv\",\"rows\":[" + string.Join(",", rows) + "]}";

    private IReadOnlyDictionary<string, List<string>> Errors(string json)
        => ((Action)(() => _parser.ParseImport(Raw(json)))).Should().Throw<TransactionValidationException>().Which.Errors;

    [Fact]
    public void ParseImport_validBody_returnsCommand()
    {
        var result = _parser.ParseImport(Raw(Body(Row(), Row(line: "3", type: "\"INCOME\"", amount: "\"1000.00\"", description: null))));

        result.FileName.Should().Be("ekstre.csv");
        result.Rows.Should().Equal(
            new NewImportRow(2, CategoryType.EXPENSE, 50.25m, new DateOnly(2026, 5, 17), 7, "Market"),
            new NewImportRow(3, CategoryType.INCOME, 1000.00m, new DateOnly(2026, 5, 17), 7, null));
    }

    [Fact]
    public void ParseImport_emptyObject_requiresFileNameAndRows()
    {
        var errors = Errors("{}");

        errors["fileName"].Should().Equal("File name is required");
        errors["rows"].Should().Equal("Must contain between 1 and 1000 rows");
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"x\"")]
    public void ParseImport_rowsNotAFilledArray_isRejected(string rows)
    {
        Errors("{\"fileName\":\"a.csv\",\"rows\":" + rows + "}")["rows"].Should().Equal("Must contain between 1 and 1000 rows");
    }

    [Fact]
    public void ParseImport_moreThanThousandRows_isRejected()
    {
        var rows = string.Join(",", Enumerable.Repeat(Row(), 1001));

        Errors(Body(rows))["rows"].Should().Equal("Must contain between 1 and 1000 rows");
    }

    [Fact]
    public void ParseImport_exactlyThousandRows_isAccepted()
    {
        _parser.ParseImport(Raw(Body(string.Join(",", Enumerable.Repeat(Row(), 1000))))).Rows.Should().HaveCount(1000);
    }

    [Fact]
    public void ParseImport_rowErrors_areKeyedByArrayIndex()
    {
        var errors = Errors(Body(Row(), Row(amount: "0", date: "\"2026-13-01\"", category: "0", type: "\"X\""), Row(description: "\"" + new string('a', 201) + "\"")));

        errors.Keys.Should().BeEquivalentTo("rows[1].amount", "rows[1].occurredOn", "rows[1].categoryId", "rows[1].type", "rows[2].description");
        errors["rows[1].amount"].Should().Equal("Amount must be greater than 0");
        errors["rows[1].occurredOn"].Should().Equal("Date must be in YYYY-MM-DD format");
        errors["rows[1].categoryId"].Should().Equal("Must be a positive integer");
        errors["rows[1].type"].Should().Equal("Type must be INCOME or EXPENSE");
        errors["rows[2].description"].Should().Equal("Description must be at most 200 characters");
    }

    [Fact]
    public void ParseImport_missingRowFields_areRequired()
    {
        var errors = Errors(Body("{}"));

        errors.Keys.Should().BeEquivalentTo("rows[0].line", "rows[0].type", "rows[0].amount", "rows[0].occurredOn", "rows[0].categoryId");
        errors["rows[0].amount"].Should().Equal("Amount is required");
        errors["rows[0].occurredOn"].Should().Equal("Date is required");
        errors["rows[0].categoryId"].Should().Equal("Category is required");
    }

    [Fact]
    public void ParseImport_rowNotAnObject_isReportedOnTheRow()
    {
        Errors(Body("5", Row()))["rows[0]"].Should().Equal("Must be an object");
    }

    [Fact]
    public void ParseImport_unknownFields_areRejectedAtBothLevels()
    {
        var errors = Errors("{\"fileName\":\"a.csv\",\"extra\":1,\"rows\":[{\"line\":1,\"type\":\"EXPENSE\",\"amount\":5,\"occurredOn\":\"2026-05-17\",\"categoryId\":1,\"bogus\":true}]}");

        errors["extra"].Should().Equal("Field is unknown or cannot be updated here");
        errors["rows[0].bogus"].Should().Equal("Field is unknown or cannot be updated here");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("\"3\"")]
    [InlineData("1.5")]
    public void ParseImport_invalidLine_isRejected(string line)
    {
        Errors(Body(Row(line: line)))["rows[0].line"].Should().Equal("Must be a positive integer");
    }

    [Fact]
    public void ParseImport_fileName_isValidated()
    {
        Errors("{\"fileName\":\"   \",\"rows\":[" + Row() + "]}")["fileName"].Should().Equal("File name is required");
        Errors("{\"fileName\":\"" + new string('a', 256) + "\",\"rows\":[" + Row() + "]}")["fileName"].Should().Equal("File name must be at most 255 characters");
        Errors("{\"fileName\":5,\"rows\":[" + Row() + "]}")["fileName"].Should().Equal("Must be a string");
    }

    [Fact]
    public void ParseImport_bodyNotAnObject_throwsJsonException()
    {
        var act = () => _parser.ParseImport(Raw("[]"));

        act.Should().Throw<JsonException>();
    }
}
