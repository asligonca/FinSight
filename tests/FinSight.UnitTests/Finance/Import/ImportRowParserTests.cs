using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Services.Import;

namespace FinSight.UnitTests.Finance.Import;

public class ImportRowParserTests
{
    private static readonly DateOnly Today = new(2026, 12, 13);

    private static ParsedImportRow Parse(string date, string amount, string? type = null, string? description = null, string? category = null)
    {
        var columns = new ImportColumns(0, 1, description is null ? null : 2, category is null ? null : 3, type is null ? null : 4);
        var cells = new[] { date, amount, description ?? string.Empty, category ?? string.Empty, type ?? string.Empty };
        return ImportRowParser.Parse(new CsvRecord(7, cells), columns, Today);
    }

    [Fact]
    public void Parse_negativeAmount_isExpenseWithAbsoluteValue()
    {
        var row = Parse("13.12.2026", "-1.234,50", description: " Market ", category: "Market");

        row.Line.Should().Be(7);
        row.OccurredOn.Should().Be(new DateOnly(2026, 12, 13));
        row.Amount.Should().Be(1234.50m);
        row.Type.Should().Be(CategoryType.EXPENSE);
        row.Description.Should().Be("Market");
        row.CategoryName.Should().Be("Market");
        row.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Parse_positiveAmount_isIncome()
    {
        Parse("13.12.2026", "5.000,00").Type.Should().Be(CategoryType.INCOME);
    }

    [Fact]
    public void Parse_typeColumn_winsOverTheSign()
    {
        var row = Parse("13.12.2026", "-50,00", type: "Gelir");

        row.Type.Should().Be(CategoryType.INCOME);
        row.Amount.Should().Be(50m);
    }

    [Fact]
    public void Parse_emptyTypeCell_fallsBackToTheSign()
    {
        Parse("13.12.2026", "-50,00", type: string.Empty).Type.Should().Be(CategoryType.EXPENSE);
    }

    [Fact]
    public void Parse_unknownTypeWord_reportsError()
    {
        var row = Parse("13.12.2026", "50,00", type: "transfer");

        row.Type.Should().BeNull();
        row.Errors.Should().Equal("Type could not be read");
    }

    [Fact]
    public void Parse_unreadableDate_reportsError()
    {
        var row = Parse("dün", "50,00");

        row.OccurredOn.Should().BeNull();
        row.Errors.Should().Equal("Date could not be read");
    }

    [Fact]
    public void Parse_dateOutOfRange_reportsTheTransactionMessages()
    {
        Parse("31.12.1899", "5").Errors.Should().Equal("Date must be on or after 1900-01-01");
        Parse("14.12.2027", "5").Errors.Should().Equal("Date can be at most one year in the future");
        Parse("13.12.2027", "5").Errors.Should().BeEmpty();
    }

    [Fact]
    public void Parse_unreadableAmount_reportsErrorAndNoType()
    {
        var row = Parse("13.12.2026", "abc");

        row.Amount.Should().BeNull();
        row.Type.Should().BeNull();
        row.Errors.Should().Equal("Amount could not be read");
    }

    [Fact]
    public void Parse_zeroAmount_reportsError()
    {
        var row = Parse("13.12.2026", "0,00");

        row.Amount.Should().BeNull();
        row.Errors.Should().Equal("Amount must be greater than 0");
    }

    [Fact]
    public void Parse_fourDecimals_reportsError()
    {
        Parse("13.12.2026", "10,5551").Errors.Should().Equal("Amount can have at most 2 decimal places");
    }

    [Fact]
    public void Parse_tooLargeAmount_reportsError()
    {
        Parse("13.12.2026", "1000000000000,00").Errors.Should().Equal("Amount is too large");
    }

    [Fact]
    public void Parse_longDescription_reportsError()
    {
        Parse("13.12.2026", "10", description: new string('a', 201)).Errors.Should().Equal("Description must be at most 200 characters");
    }

    [Fact]
    public void Parse_everythingWrong_collectsAllErrors()
    {
        Parse("x", "y").Errors.Should().Equal("Date could not be read", "Amount could not be read");
    }

    [Fact]
    public void Parse_missingCells_areTreatedAsEmpty()
    {
        var row = ImportRowParser.Parse(new CsvRecord(3, ["13.12.2026"]), new ImportColumns(0, 1, 2, 3, 4), Today);

        row.Errors.Should().Equal("Amount could not be read");
        row.Description.Should().BeNull();
        row.CategoryName.Should().BeNull();
    }
}
