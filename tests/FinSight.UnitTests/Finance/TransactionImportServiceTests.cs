using System.Text;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.Modules.Finance.Services;
using FinSight.Modules.Finance.Services.Import;
using FinSight.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Npgsql;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;
using TransactionImportEntity = FinSight.Modules.Finance.Entities.TransactionImport;

namespace FinSight.UnitTests.Finance;

public class TransactionImportServiceTests
{
    private static readonly DateOnly Day = new(2026, 12, 13);

    private readonly ITransactionImportRepository _imports = Substitute.For<ITransactionImportRepository>();
    private readonly ICategoryService _categories = Substitute.For<ICategoryService>();
    private readonly ICardService _cards = Substitute.For<ICardService>();
    private readonly TransactionImportService _service;

    public TransactionImportServiceTests()
    {
        _service = new TransactionImportService(_imports, _categories, _cards, new PassThroughUnitOfWork(), TestClock.Create(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero)));
        _imports.FindExistingFingerprintsAsync(Arg.Any<long>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([]);
        _imports.ListManualKeysAsync(Arg.Any<long>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        _imports.ListRecentDescriptionCategoriesAsync(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns([]);
        _imports.When(r => r.Add(Arg.Any<TransactionImportEntity>()))
            .Do(c => typeof(TransactionImportEntity).GetProperty(nameof(TransactionImportEntity.Id))!.SetValue(c.Arg<TransactionImportEntity>(), 55L));
        GivenCategories(Category(1, "Market"), Category(2, "Maaş", CategoryType.INCOME), Category(3, "Faturalar"));
    }

    private static CategoryResponse Category(long id, string name, CategoryType type = CategoryType.EXPENSE, bool archived = false)
        => new(id, name, type, "#F57C00", "cart", archived, TestClock.Start);

    private void GivenCategories(params CategoryResponse[] categories)
        => _categories.ListAsync(1, Arg.Any<CategoryListQuery>(), Arg.Any<CancellationToken>()).Returns(categories);

    private static byte[] Csv(string text) => Encoding.UTF8.GetBytes(text);

    private static NewImportRow Row(int line = 2, long categoryId = 1, decimal amount = 50m, string? description = "Market", CategoryType type = CategoryType.EXPENSE)
        => new(line, type, amount, Day, categoryId, description);

    private static NewImport Import(params NewImportRow[] rows) => new("ekstre.csv", rows);

    private static IReadOnlyDictionary<string, List<string>> ErrorsOf(Exception e) => ((TransactionValidationException)e).Errors;

    private static DbUpdateException Violation(string sqlState, string constraint)
        => new("save failed", new PostgresException("boom", "ERROR", "ERROR", sqlState, constraintName: constraint));

    [Fact]
    public async Task Preview_negativeAndPositiveAmounts_takeTheirTypeFromTheSign()
    {
        var preview = await _service.PreviewAsync(1, "C:\\Users\\a\\ekstre.csv", Csv("Tarih;Açıklama;Tutar\n13.12.2026;Market;-50,00\n01.12.2026;Maaş;5.000,00\n"));

        preview.FileName.Should().Be("ekstre.csv");
        preview.TotalRows.Should().Be(2);
        preview.ValidRows.Should().Be(2);
        preview.Rows.Select(r => (r.Line, r.Type, r.Amount)).Should().Equal(
            (2, (CategoryType?)CategoryType.EXPENSE, (decimal?)50m),
            (3, (CategoryType?)CategoryType.INCOME, (decimal?)5000m));
        preview.Rows[0].OccurredOn.Should().Be(Day);
        preview.Rows[0].Description.Should().Be("Market");
    }

    [Fact]
    public async Task Preview_explicitTypeColumn_isUsed()
    {
        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Tutar;Tür\n13.12.2026;50,00;Gider\n13.12.2026;70,00;Gelir\n"));

        preview.Rows.Select(r => r.Type).Should().Equal(CategoryType.EXPENSE, CategoryType.INCOME);
    }

    [Fact]
    public async Task Preview_categoryNameMatch_winsOverDescriptionHistory_andIgnoresTurkishCase()
    {
        _imports.ListRecentDescriptionCategoriesAsync(1, Arg.Any<CancellationToken>()).Returns([new DescriptionCategory("Migros", CategoryType.EXPENSE, 3)]);

        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Açıklama;Tutar;Kategori\n13.12.2026;Migros;-50,00;MARKET\n"));

        preview.Rows[0].SuggestedCategoryId.Should().Be(1);
        preview.Rows[0].CategoryName.Should().Be("MARKET");
    }

    [Fact]
    public async Task Preview_categoryNameWithTurkishDottedI_matchesCaseInsensitively()
    {
        GivenCategories(Category(9, "Ulaşım"), Category(10, "İletişim"));

        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Tutar;Kategori\n13.12.2026;-5,00;iletişim\n13.12.2026;-5,00;ULAŞIM\n"));

        preview.Rows.Select(r => r.SuggestedCategoryId).Should().Equal(10L, 9L);
    }

    [Fact]
    public async Task Preview_categoryNameOfOtherType_isNotSuggested()
    {
        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Tutar;Kategori\n13.12.2026;-50,00;Maaş\n"));

        preview.Rows[0].SuggestedCategoryId.Should().BeNull();
    }

    [Fact]
    public async Task Preview_archivedCategoryName_isNotSuggested()
    {
        GivenCategories(Category(1, "Market", archived: true));

        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Tutar;Kategori\n13.12.2026;-50,00;Market\n"));

        preview.Rows[0].SuggestedCategoryId.Should().BeNull();
    }

    [Fact]
    public async Task Preview_withoutNameMatch_usesTheCategoryOfTheMostRecentSameDescription()
    {
        _imports.ListRecentDescriptionCategoriesAsync(1, Arg.Any<CancellationToken>()).Returns(
        [
            new DescriptionCategory("migros   ankara", CategoryType.EXPENSE, 3),
            new DescriptionCategory("Migros Ankara", CategoryType.EXPENSE, 1),
            new DescriptionCategory("Migros Ankara", CategoryType.INCOME, 2),
        ]);

        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Açıklama;Tutar\n13.12.2026;MIGROS Ankara;-50,00\n13.12.2026;Başka;-20,00\n"));

        preview.Rows[0].SuggestedCategoryId.Should().Be(3);
        preview.Rows[1].SuggestedCategoryId.Should().BeNull();
    }

    [Fact]
    public async Task Preview_descriptionHistory_respectsType()
    {
        _imports.ListRecentDescriptionCategoriesAsync(1, Arg.Any<CancellationToken>()).Returns([new DescriptionCategory("Ek iş", CategoryType.INCOME, 2)]);

        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Açıklama;Tutar\n13.12.2026;Ek iş;100,00\n13.12.2026;Ek iş;-100,00\n"));

        preview.Rows.Select(r => r.SuggestedCategoryId).Should().Equal(2L, null);
    }

    [Fact]
    public async Task Preview_alreadyImportedRows_areFlaggedByFingerprint()
    {
        var first = ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 50m, "Market", 1);
        _imports.FindExistingFingerprintsAsync(1, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns([first]);

        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Açıklama;Tutar\n13.12.2026;Market;-50,00\n13.12.2026;Market;-50,00\n13.12.2026;Kira;-50,00\n"));

        preview.Rows.Select(r => r.AlreadyImported).Should().Equal(true, false, false);
        preview.AlreadyImportedRows.Should().Be(1);
        preview.ValidRows.Should().Be(3);
    }

    [Fact]
    public async Task Preview_fingerprintsUseOccurrenceIndexAmongIdenticalRows()
    {
        IReadOnlyCollection<string>? asked = null;
        _imports.FindExistingFingerprintsAsync(1, Arg.Do<IReadOnlyCollection<string>>(f => asked = f), Arg.Any<CancellationToken>()).Returns([]);

        await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Açıklama;Tutar\n13.12.2026;Market;-50,00\n13.12.2026;Market;-50,00\n"));

        asked.Should().Equal(
            ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 50m, "Market", 1),
            ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 50m, "Market", 2));
    }

    [Fact]
    public async Task Preview_manualTransactionWithSameDateTypeAndAmount_isAPossibleDuplicate()
    {
        _imports.ListManualKeysAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns([new TransactionKey(Day, CategoryType.EXPENSE, 50m)]);

        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Tutar\n13.12.2026;-50,00\n13.12.2026;50,00\n13.12.2026;-51,00\n"));

        preview.Rows.Select(r => r.PossibleDuplicate).Should().Equal(true, false, false);
        preview.Rows.Should().OnlyContain(r => !r.AlreadyImported);
    }

    [Fact]
    public async Task Preview_manualKeyLookup_coversTheDateRangeOfTheFile()
    {
        await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Tutar\n13.12.2026;-50,00\n01.11.2026;-5,00\n"));

        await _imports.Received(1).ListManualKeysAsync(1, new DateOnly(2026, 11, 1), Day, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Preview_rowErrors_areReportedPerRow_andInvalidRowsAreNotCounted()
    {
        var preview = await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Tutar;Tür\nx;-50,00;\n13.12.2026;abc;\n13.12.2026;10,00;belirsiz\n13.12.2026;10,00;Gelir\n"));

        preview.TotalRows.Should().Be(4);
        preview.ValidRows.Should().Be(1);
        preview.Rows[0].Errors.Should().Equal("Date could not be read");
        preview.Rows[1].Errors.Should().Equal("Amount could not be read");
        preview.Rows[2].Errors.Should().Equal("Type could not be read");
        preview.Rows[3].Errors.Should().BeEmpty();
        preview.Rows.Take(3).Should().OnlyContain(r => !r.AlreadyImported && !r.PossibleDuplicate);
    }

    [Fact]
    public async Task Preview_invalidFile_throwsFileErrors()
    {
        var empty = () => _service.PreviewAsync(1, "a.csv", []);
        var noColumns = () => _service.PreviewAsync(1, "a.csv", Csv("a;b\n1;2\n"));

        ErrorsOf((await empty.Should().ThrowAsync<TransactionValidationException>()).Which)["file"].Should().Equal("File is required");
        ErrorsOf((await noColumns.Should().ThrowAsync<TransactionValidationException>()).Which)["file"].Should().Equal("Required columns: date, amount");
    }

    [Fact]
    public async Task Preview_neverWrites()
    {
        await _service.PreviewAsync(1, "a.csv", Csv("Tarih;Tutar\n13.12.2026;-50,00\n"));

        _imports.DidNotReceive().Add(Arg.Any<TransactionEntity>());
        _imports.DidNotReceive().Add(Arg.Any<TransactionImportEntity>());
        await _imports.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("", "import.csv")]
    [InlineData("   ", "import.csv")]
    [InlineData("/tmp/x/ekstre.csv", "ekstre.csv")]
    public async Task Preview_fileName_isNormalised(string raw, string expected)
    {
        var preview = await _service.PreviewAsync(1, raw, Csv("Tarih;Tutar\n13.12.2026;-50,00\n"));

        preview.FileName.Should().Be(expected);
    }

    [Fact]
    public async Task Import_savesTheImportRecordAndTransactionsWithFingerprints()
    {
        var added = new List<TransactionEntity>();
        _imports.When(r => r.Add(Arg.Any<TransactionEntity>())).Do(c => added.Add(c.Arg<TransactionEntity>()));
        _imports.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);

        var result = await _service.ImportAsync(1, Import(Row(), Row(2, 2, 1000m, "Maaş", CategoryType.INCOME)));

        result.Should().Be(new ImportResult(55, 2, 0));
        _imports.Received(1).Add(Arg.Is<TransactionImportEntity>(i => i.UserId == 1 && i.FileName == "ekstre.csv" && i.RowCount == 2));
        added.Should().HaveCount(2);
        added.Should().OnlyContain(t => t.Source == TransactionSource.IMPORT && t.UserId == 1 && t.ImportId == 55 && t.ImportFingerprint != null);
        added.Select(t => t.CategoryId).Should().Equal(1, 2);
        added.Select(t => t.ImportFingerprint).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Import_identicalRowsInOneRequest_areBothInserted()
    {
        var added = new List<TransactionEntity>();
        _imports.When(r => r.Add(Arg.Any<TransactionEntity>())).Do(c => added.Add(c.Arg<TransactionEntity>()));

        var result = await _service.ImportAsync(1, Import(Row(), Row()));

        result.Imported.Should().Be(2);
        added.Select(t => t.ImportFingerprint).Should().Equal(
            ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 50m, "Market", 1),
            ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 50m, "Market", 2));
    }

    [Fact]
    public async Task Import_rowsWithExistingFingerprint_areSkipped_andRowCountIsWhatWasInserted()
    {
        var added = new List<TransactionEntity>();
        _imports.When(r => r.Add(Arg.Any<TransactionEntity>())).Do(c => added.Add(c.Arg<TransactionEntity>()));
        _imports.FindExistingFingerprintsAsync(1, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 50m, "Market", 1)]);

        var result = await _service.ImportAsync(1, Import(Row(), Row()));

        result.Imported.Should().Be(1);
        result.SkippedAlreadyImported.Should().Be(1);
        added.Should().ContainSingle().Which.ImportFingerprint.Should().Be(ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 50m, "Market", 2));
        _imports.Received(1).Add(Arg.Is<TransactionImportEntity>(i => i.RowCount == 1));
    }

    [Fact]
    public async Task Import_everythingAlreadyImported_createsNoRecord()
    {
        _imports.FindExistingFingerprintsAsync(1, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([ImportValues.Fingerprint(Day, CategoryType.EXPENSE, 50m, "Market", 1)]);

        var result = await _service.ImportAsync(1, Import(Row()));

        result.Should().Be(new ImportResult(null, 0, 1));
        _imports.DidNotReceive().Add(Arg.Any<TransactionImportEntity>());
        _imports.DidNotReceive().Add(Arg.Any<TransactionEntity>());
    }

    [Fact]
    public async Task Import_categoryProblems_areReportedPerRowAndNothingIsSaved()
    {
        GivenCategories(Category(1, "Market"), Category(2, "Maaş", CategoryType.INCOME), Category(4, "Eski", archived: true));

        var act = () => _service.ImportAsync(1, Import(Row(2, 1), Row(3, 99), Row(4, 4), Row(5, 2, type: CategoryType.EXPENSE)));

        var errors = ErrorsOf((await act.Should().ThrowAsync<TransactionValidationException>()).Which);
        errors.Keys.Should().BeEquivalentTo("rows[1].categoryId", "rows[2].categoryId", "rows[3].categoryId");
        errors["rows[1].categoryId"].Should().Equal("Category not found");
        errors["rows[2].categoryId"].Should().Equal("Category is archived");
        errors["rows[3].categoryId"].Should().Equal("Transaction type must match the category type");
        _imports.DidNotReceive().Add(Arg.Any<TransactionEntity>());
        _imports.DidNotReceive().Add(Arg.Any<TransactionImportEntity>());
    }

    [Fact]
    public async Task Import_rowCountOutOfRange_isRejected()
    {
        var none = () => _service.ImportAsync(1, Import());
        var tooMany = () => _service.ImportAsync(1, Import(Enumerable.Repeat(Row(), 1001).ToArray()));

        ErrorsOf((await none.Should().ThrowAsync<TransactionValidationException>()).Which)["rows"].Should().Equal("Must contain between 1 and 1000 rows");
        ErrorsOf((await tooMany.Should().ThrowAsync<TransactionValidationException>()).Which)["rows"].Should().Equal("Must contain between 1 and 1000 rows");
    }

    [Fact]
    public async Task Import_uniqueViolationOnFingerprint_retriesOnce()
    {
        var calls = 0;
        _imports.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => ++calls == 2 ? Task.FromException(Violation("23505", "uk_transactions_user_import_fingerprint")) : Task.CompletedTask);

        var result = await _service.ImportAsync(1, Import(Row()));

        result.Imported.Should().Be(1);
        await _imports.Received(2).FindExistingFingerprintsAsync(1, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_uniqueViolationTwice_isRethrown()
    {
        _imports.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23505", "uk_transactions_user_import_fingerprint"));

        var act = () => _service.ImportAsync(1, Import(Row()));

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Import_categoryForeignKeyViolation_becomesValidationError()
    {
        _imports.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23503", "fk_transactions_category"));

        var act = () => _service.ImportAsync(1, Import(Row()));

        ErrorsOf((await act.Should().ThrowAsync<TransactionValidationException>()).Which)["rows"].Should().Equal("Category not found");
    }

    [Fact]
    public async Task Import_archivedCategoryRace_becomesValidationError()
    {
        _imports.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23514", "trg_transactions_category_active"));

        var act = () => _service.ImportAsync(1, Import(Row()));

        ErrorsOf((await act.Should().ThrowAsync<TransactionValidationException>()).Which)["rows"].Should().Equal("Category is archived");
    }

    [Fact]
    public async Task List_returnsTheRepositoryRows()
    {
        var rows = new List<ImportSummary> { new(2, "b.csv", 3, TestClock.Start), new(1, "a.csv", 1, TestClock.Start) };
        _imports.ListAsync(1, Arg.Any<CancellationToken>()).Returns(rows);

        (await _service.ListAsync(1)).Should().Equal(rows);
    }

    [Fact]
    public async Task Delete_removesTheImport()
    {
        var import = TransactionImportEntity.Create(1, "a.csv", 2);
        _imports.FindAsync(1, 5, Arg.Any<CancellationToken>()).Returns(import);

        await _service.DeleteAsync(1, 5);

        _imports.Received(1).Remove(import);
        await _imports.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_missingImport_throwsNotFound()
    {
        _imports.FindAsync(1, 5, Arg.Any<CancellationToken>()).Returns((TransactionImportEntity?)null);

        var act = () => _service.DeleteAsync(1, 5);

        await act.Should().ThrowAsync<ImportNotFoundException>();
        _imports.DidNotReceive().Remove(Arg.Any<TransactionImportEntity>());
    }
}
