using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Repositories;
using FinSight.Modules.Finance.Services;
using FinSight.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Npgsql;
using TransactionEntity = FinSight.Modules.Finance.Entities.Transaction;

namespace FinSight.UnitTests.Finance;

public class TransactionServiceTests
{
    private static readonly DateOnly Day = new(2026, 5, 17);

    private readonly ITransactionRepository _transactions = Substitute.For<ITransactionRepository>();
    private readonly ICategoryService _categories = Substitute.For<ICategoryService>();
    private readonly ICardService _cards = Substitute.For<ICardService>();
    private readonly TransactionService _service;

    public TransactionServiceTests()
    {
        _service = new TransactionService(_transactions, _categories, _cards, new PassThroughUnitOfWork());
    }

    private static CategoryResponse Category(long id = 7, CategoryType type = CategoryType.EXPENSE, bool archived = false)
        => new(id, "Market", type, "#F57C00", "cart", archived, TestClock.Start);

    private static TransactionEntity Entity(long categoryId = 7, CategoryType type = CategoryType.EXPENSE)
        => TransactionEntity.Create(1, categoryId, type, 10m, Day, "eski");

    private void GivenCategory(CategoryResponse? category, long id = 7)
        => _categories.FindAsync(1, id, Arg.Any<CancellationToken>()).Returns(category);

    private void GivenTransaction(long id, TransactionEntity? entity)
        => _transactions.FindAsync(1, id, Arg.Any<CancellationToken>()).Returns(entity);

    private static NewTransaction New(CategoryType type = CategoryType.EXPENSE, long categoryId = 7)
        => new(type, 12.5m, Day, categoryId, "kahve");

    private static DbUpdateException Violation(string sqlState, string constraint)
        => new("save failed", new PostgresException("boom", "ERROR", "ERROR", sqlState, constraintName: constraint));

    private static IReadOnlyDictionary<string, List<string>> ErrorsOf(Exception e) => ((TransactionValidationException)e).Errors;

    [Fact]
    public async Task Create_savesTheEntityAndReturnsCategoryDetails()
    {
        GivenCategory(Category());

        var result = await _service.CreateAsync(1, New());

        result.Amount.Should().Be(12.5m);
        result.Type.Should().Be(CategoryType.EXPENSE);
        result.Description.Should().Be("kahve");
        result.CategoryName.Should().Be("Market");
        result.CategoryColor.Should().Be("#F57C00");
        result.CategoryIcon.Should().Be("cart");
        result.CategoryArchived.Should().BeFalse();
        _transactions.Received(1).Add(Arg.Is<TransactionEntity>(t => t.UserId == 1 && t.CategoryId == 7 && t.Amount == 12.5m));
        await _transactions.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_missingCategory_throwsValidationOnCategoryId()
    {
        GivenCategory(null);

        var act = () => _service.CreateAsync(1, New());

        var errors = ErrorsOf((await act.Should().ThrowAsync<TransactionValidationException>()).Which);
        errors["categoryId"].Should().Equal("Category not found");
        _transactions.DidNotReceive().Add(Arg.Any<TransactionEntity>());
    }

    [Fact]
    public async Task Create_categoryOfAnotherUser_throwsValidationOnCategoryId()
    {
        _categories.FindAsync(2, 7, Arg.Any<CancellationToken>()).Returns(Category());
        GivenCategory(null);

        var act = () => _service.CreateAsync(1, New());

        ErrorsOf((await act.Should().ThrowAsync<TransactionValidationException>()).Which)["categoryId"].Should().Equal("Category not found");
    }

    [Fact]
    public async Task Create_typeDiffersFromCategory_throwsTypeMismatch()
    {
        GivenCategory(Category(type: CategoryType.INCOME));

        var act = () => _service.CreateAsync(1, New(CategoryType.EXPENSE));

        await act.Should().ThrowAsync<CategoryTypeMismatchException>();
        _transactions.DidNotReceive().Add(Arg.Any<TransactionEntity>());
    }

    [Fact]
    public async Task Create_archivedCategory_throwsArchived()
    {
        GivenCategory(Category(archived: true));

        var act = () => _service.CreateAsync(1, New());

        await act.Should().ThrowAsync<CategoryArchivedException>();
        _transactions.DidNotReceive().Add(Arg.Any<TransactionEntity>());
    }

    [Fact]
    public async Task Create_foreignKeyRace_mapsToCategoryNotFound()
    {
        GivenCategory(Category());
        _transactions.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23503", "fk_transactions_category"));

        var act = () => _service.CreateAsync(1, New());

        ErrorsOf((await act.Should().ThrowAsync<TransactionValidationException>()).Which)["categoryId"].Should().Equal("Category not found");
    }

    [Fact]
    public async Task Create_archivedCategoryRace_mapsToCategoryArchived()
    {
        GivenCategory(Category());
        _transactions.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23514", "trg_transactions_category_active"));

        var act = () => _service.CreateAsync(1, New());

        await act.Should().ThrowAsync<CategoryArchivedException>();
    }

    [Fact]
    public async Task Create_otherCheckViolation_isNotMapped()
    {
        GivenCategory(Category());
        _transactions.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23514", "trg_transactions_origin_immutable"));

        var act = () => _service.CreateAsync(1, New());

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Create_otherDatabaseError_isNotMapped()
    {
        GivenCategory(Category());
        _transactions.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23503", "fk_transactions_user"));

        var act = () => _service.CreateAsync(1, New());

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Update_amountOnArchivedCategory_stillWorks()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category(archived: true));

        var result = await _service.UpdateAsync(1, 5, new TransactionUpdate(null, new TransactionUpdate.Change<decimal>(99m), null, null, null));

        result.Amount.Should().Be(99m);
        result.CategoryArchived.Should().BeTrue();
        await _transactions.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_sameCategoryIdOnArchivedCategory_stillWorks()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category(archived: true));

        var result = await _service.UpdateAsync(1, 5, new TransactionUpdate(null, null, null, new TransactionUpdate.Change<long>(7), null));

        result.CategoryId.Should().Be(7);
    }

    [Fact]
    public async Task Update_movingToArchivedCategory_throwsArchived()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category(id: 8, archived: true), 8);

        var act = () => _service.UpdateAsync(1, 5, new TransactionUpdate(null, null, null, new TransactionUpdate.Change<long>(8), null));

        await act.Should().ThrowAsync<CategoryArchivedException>();
        await _transactions.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Update_movingToCategoryOfOtherType_throwsTypeMismatch()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category(id: 8, type: CategoryType.INCOME), 8);

        var act = () => _service.UpdateAsync(1, 5, new TransactionUpdate(null, null, null, new TransactionUpdate.Change<long>(8), null));

        await act.Should().ThrowAsync<CategoryTypeMismatchException>();
    }

    [Fact]
    public async Task Update_onlyTypeWithCurrentCategoryOfOtherType_throwsTypeMismatch()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category());

        var act = () => _service.UpdateAsync(1, 5, new TransactionUpdate(new TransactionUpdate.Change<CategoryType>(CategoryType.INCOME), null, null, null, null));

        await act.Should().ThrowAsync<CategoryTypeMismatchException>();
    }

    [Fact]
    public async Task Update_typeAndCategoryTogether_movesBoth()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category(id: 8, type: CategoryType.INCOME), 8);

        var result = await _service.UpdateAsync(1, 5, new TransactionUpdate(
            new TransactionUpdate.Change<CategoryType>(CategoryType.INCOME), null, null, new TransactionUpdate.Change<long>(8), null));

        result.Type.Should().Be(CategoryType.INCOME);
        result.CategoryId.Should().Be(8);
    }

    [Fact]
    public async Task Update_changesOnlySentFields_andClearsDescription()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category());

        var result = await _service.UpdateAsync(1, 5, new TransactionUpdate(
            null, null, new TransactionUpdate.Change<DateOnly>(new DateOnly(2026, 1, 1)), null, new TransactionUpdate.Change<string?>(null)));

        result.OccurredOn.Should().Be(new DateOnly(2026, 1, 1));
        result.Amount.Should().Be(10m);
        result.Description.Should().BeNull();
    }

    [Fact]
    public async Task Update_missingTransaction_throwsNotFound()
    {
        GivenTransaction(5, null);

        var act = () => _service.UpdateAsync(1, 5, new TransactionUpdate(null, new TransactionUpdate.Change<decimal>(1m), null, null, null));

        await act.Should().ThrowAsync<TransactionNotFoundException>();
    }

    [Fact]
    public async Task Update_missingCategory_throwsValidationOnCategoryId()
    {
        GivenTransaction(5, Entity());
        GivenCategory(null, 8);

        var act = () => _service.UpdateAsync(1, 5, new TransactionUpdate(null, null, null, new TransactionUpdate.Change<long>(8), null));

        ErrorsOf((await act.Should().ThrowAsync<TransactionValidationException>()).Which)["categoryId"].Should().Equal("Category not found");
    }

    [Fact]
    public async Task Update_foreignKeyRace_mapsToCategoryNotFound()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category(id: 8), 8);
        _transactions.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23503", "fk_transactions_category"));

        var act = () => _service.UpdateAsync(1, 5, new TransactionUpdate(null, null, null, new TransactionUpdate.Change<long>(8), null));

        ErrorsOf((await act.Should().ThrowAsync<TransactionValidationException>()).Which)["categoryId"].Should().Equal("Category not found");
    }

    [Fact]
    public async Task Update_archivedCategoryRace_mapsToCategoryArchived()
    {
        GivenTransaction(5, Entity());
        GivenCategory(Category(id: 8), 8);
        _transactions.SaveChangesAsync(Arg.Any<CancellationToken>()).Throws(Violation("23514", "trg_transactions_category_active"));

        var act = () => _service.UpdateAsync(1, 5, new TransactionUpdate(null, null, null, new TransactionUpdate.Change<long>(8), null));

        await act.Should().ThrowAsync<CategoryArchivedException>();
    }

    [Fact]
    public async Task Get_missingOrForeignTransaction_throwsNotFound()
    {
        _transactions.FindDetailAsync(1, 5, Arg.Any<CancellationToken>()).Returns((TransactionResponse?)null);

        var act = () => _service.GetAsync(1, 5);

        await act.Should().ThrowAsync<TransactionNotFoundException>();
    }

    [Fact]
    public async Task Get_existingTransaction_returnsIt()
    {
        var response = new TransactionResponse(5, CategoryType.EXPENSE, 10m, Day, 7, "Market", "#F57C00", "cart", false, null, TransactionSource.MANUAL, TestClock.Start, TestClock.Start);
        _transactions.FindDetailAsync(1, 5, Arg.Any<CancellationToken>()).Returns(response);

        (await _service.GetAsync(1, 5)).Should().Be(response);
    }

    [Fact]
    public async Task Delete_removesTheEntity()
    {
        var entity = Entity();
        GivenTransaction(5, entity);

        await _service.DeleteAsync(1, 5);

        _transactions.Received(1).Remove(entity);
        await _transactions.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delete_missingTransaction_throwsNotFound()
    {
        GivenTransaction(5, null);

        var act = () => _service.DeleteAsync(1, 5);

        await act.Should().ThrowAsync<TransactionNotFoundException>();
    }

    [Fact]
    public async Task List_returnsPageWithTotalCount()
    {
        var query = new TransactionListQuery(Page: 2, PageSize: 10);
        _transactions.ListAsync(1, query, Arg.Any<CancellationToken>()).Returns((new List<TransactionResponse>(), 25));

        var page = await _service.ListAsync(1, query);

        page.Page.Should().Be(2);
        page.PageSize.Should().Be(10);
        page.TotalCount.Should().Be(25);
        page.Items.Should().BeEmpty();
    }

    private static CategoryTotal Total(long id, string name, CategoryType type, decimal total, int count)
        => new(id, name, "#112233", "cart", type, total, count);

    [Fact]
    public async Task GetMonthlySummary_queriesFullMonthAndPreviousMonth()
    {
        _transactions.GetCategoryTotalsAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        _transactions.GetTotalsAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new PreviousMonthTotals(5m, 7m));

        var result = await _service.GetMonthlySummaryAsync(1, 2028, 2);

        await _transactions.Received(1).GetCategoryTotalsAsync(1, new DateOnly(2028, 2, 1), new DateOnly(2028, 2, 29), Arg.Any<CancellationToken>());
        await _transactions.Received(1).GetTotalsAsync(1, new DateOnly(2028, 1, 1), new DateOnly(2028, 1, 31), Arg.Any<CancellationToken>());
        result.Month.Should().Be("2028-02");
        result.PreviousMonth.Should().Be(new PreviousMonthTotals(5m, 7m));
    }

    [Fact]
    public async Task GetMonthlySummary_january_looksAtDecemberOfPreviousYear()
    {
        _transactions.GetCategoryTotalsAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        _transactions.GetTotalsAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new PreviousMonthTotals(0m, 0m));

        await _service.GetMonthlySummaryAsync(1, 2027, 1);

        await _transactions.Received(1).GetTotalsAsync(1, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetMonthlySummary_emptyMonth_returnsZeros()
    {
        _transactions.GetCategoryTotalsAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns([]);
        _transactions.GetTotalsAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new PreviousMonthTotals(0m, 0m));

        var result = await _service.GetMonthlySummaryAsync(1, 2026, 5);

        result.Income.Should().Be(0m);
        result.Expense.Should().Be(0m);
        result.Balance.Should().Be(0m);
        result.TransactionCount.Should().Be(0);
        result.ByCategory.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMonthlySummary_mapsTotalsOrderingAndShares()
    {
        _transactions.GetCategoryTotalsAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(
        [
            Total(1, "Şeker", CategoryType.EXPENSE, 10m, 1),
            Total(2, "Maaş", CategoryType.INCOME, 3000m, 1),
            Total(3, "Çay", CategoryType.EXPENSE, 10m, 2),
            Total(4, "Kira", CategoryType.EXPENSE, 80m, 1),
            Total(5, "Ek gelir", CategoryType.INCOME, 1000m, 3),
        ]);
        _transactions.GetTotalsAsync(1, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new PreviousMonthTotals(1m, 2m));

        var result = await _service.GetMonthlySummaryAsync(1, 2026, 5);

        result.Income.Should().Be(4000m);
        result.Expense.Should().Be(100m);
        result.Balance.Should().Be(3900m);
        result.TransactionCount.Should().Be(8);
        result.ByCategory.Select(c => c.CategoryId).Should().Equal(2, 5, 4, 3, 1);
        result.ByCategory.Select(c => c.Share).Should().Equal(75.0m, 25.0m, 80.0m, 10.0m, 10.0m);
        result.ByCategory[0].Should().Be(new CategorySummary(2, "Maaş", "#112233", "cart", CategoryType.INCOME, 3000m, 1, 75.0m));
    }
}
