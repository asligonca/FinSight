using FinSight.Modules.Budget.Dtos;
using FinSight.Modules.Budget.Exceptions;
using FinSight.Modules.Budget.Repositories;
using FinSight.Modules.Budget.Services;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.SharedKernel.Text;
using FinSight.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using BudgetEntity = FinSight.Modules.Budget.Entities.Budget;

namespace FinSight.UnitTests.Budget;

public class BudgetServiceTests
{
    private static readonly YearMonth December = new(2026, 12);
    private static readonly YearMonth January = new(2027, 1);

    private readonly FakeFinance _finance = new FakeFinance()
        .Category(1, "Market")
        .Category(2, "Ulaşım")
        .Category(3, "Eski", archived: true)
        .Category(4, "Maaş", CategoryType.INCOME);

    private readonly FakeBudgetRepository _budgets = new();
    private readonly BudgetService _service;

    public BudgetServiceTests()
    {
        _service = new BudgetService(_budgets, _finance, _finance, new PassThroughUnitOfWork());
    }

    private sealed class FakeBudgetRepository : IBudgetRepository
    {
        public List<BudgetEntity> Items { get; } = [];

        public Exception? FailOnSave { get; set; }

        public Task<BudgetEntity?> FindAsync(long userId, long id, CancellationToken cancellationToken)
            => Task.FromResult(Items.FirstOrDefault(b => b.UserId == userId && b.Id == id));

        public Task<List<BudgetEntity>> ListAsync(long userId, DateOnly month, CancellationToken cancellationToken)
            => Task.FromResult(Items.Where(b => b.UserId == userId && b.Month == month).ToList());

        public void Add(BudgetEntity budget) => Items.Add(budget);

        public void Remove(BudgetEntity budget) => Items.Remove(budget);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => FailOnSave is null ? Task.CompletedTask : Task.FromException(FailOnSave);
    }

    private void GivenBudget(long categoryId, decimal amount, YearMonth? month = null, long userId = 1)
        => _budgets.Items.Add(BudgetEntity.Create(userId, categoryId, month ?? December, amount));

    private static DbUpdateException Violation(string sqlState, string constraint)
        => new("save failed", new PostgresException("boom", "ERROR", "ERROR", sqlState, constraintName: constraint));

    [Fact]
    public async Task GetMonth_combinesBudgetsWithSpending()
    {
        GivenBudget(1, 1000m);
        GivenBudget(2, 500m);
        GivenBudget(1, 9999m, January);
        GivenBudget(1, 9999m, userId: 2);
        _finance.Spend("2026-12", 1, 250m).Spend("2026-12", 2, 600m).Spend("2026-12", 3, 40m).Spend("2026-12", 4, 5000m);

        var result = await _service.GetMonthAsync(1, December);

        result.Month.Should().Be("2026-12");
        result.TotalBudget.Should().Be(1500m);
        result.TotalSpent.Should().Be(850m);
        result.Remaining.Should().Be(650m);
        result.UnbudgetedSpent.Should().Be(40m);
        result.Items.Select(i => i.CategoryId).Should().Equal(2L, 1L);
        result.Items[0].UsedPercent.Should().Be(120.0m);
        result.Items[0].Remaining.Should().Be(-100m);
        result.Items[0].Status.Should().Be(BudgetStatus.EXCEEDED);
        result.Items[1].UsedPercent.Should().Be(25.0m);
        result.Items[1].Status.Should().Be(BudgetStatus.OK);
        result.Unbudgeted.Select(u => u.CategoryId).Should().Equal(3L);
    }

    [Fact]
    public async Task GetMonth_keepsBudgetsOfArchivedCategories()
    {
        GivenBudget(3, 100m);

        var result = await _service.GetMonthAsync(1, December);

        result.Items.Single().CategoryArchived.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, BudgetStatus.OK)]
    [InlineData(79.99, BudgetStatus.OK)]
    [InlineData(80, BudgetStatus.WARNING)]
    [InlineData(100, BudgetStatus.WARNING)]
    [InlineData(100.01, BudgetStatus.EXCEEDED)]
    public void StatusOf_usesEightyPercentAndTheLimit(double spent, BudgetStatus expected)
    {
        BudgetService.StatusOf(100m, (decimal)spent).Should().Be(expected);
    }

    [Fact]
    public async Task Create_returnsTheBudgetWithCurrentSpending()
    {
        _finance.Spend("2026-12", 1, 90m);

        var result = await _service.CreateAsync(1, new NewBudget(December, 1, 100m));

        result.Month.Should().Be("2026-12");
        result.CategoryName.Should().Be("Market");
        result.Spent.Should().Be(90m);
        result.Status.Should().Be(BudgetStatus.WARNING);
        _budgets.Items.Single().Month.Should().Be(new DateOnly(2026, 12, 1));
    }

    [Fact]
    public async Task Create_unknownCategory_failsOnCategoryId()
    {
        var act = () => _service.CreateAsync(1, new NewBudget(December, 99, 100m));

        var exception = (await act.Should().ThrowAsync<BudgetValidationException>()).Which;
        exception.Errors["categoryId"].Should().Equal("Category not found");
    }

    [Fact]
    public async Task Create_incomeCategory_isRejected()
    {
        var act = () => _service.CreateAsync(1, new NewBudget(December, 4, 100m));

        await act.Should().ThrowAsync<BudgetCategoryNotExpenseException>();
    }

    [Fact]
    public async Task Create_archivedCategory_isRejected()
    {
        var act = () => _service.CreateAsync(1, new NewBudget(December, 3, 100m));

        await act.Should().ThrowAsync<CategoryArchivedException>();
    }

    [Fact]
    public async Task Create_uniqueViolation_becomesBudgetExists()
    {
        _budgets.FailOnSave = Violation("23505", "uk_budgets_user_month_category");

        var act = () => _service.CreateAsync(1, new NewBudget(December, 1, 100m));

        await act.Should().ThrowAsync<BudgetExistsException>();
    }

    [Fact]
    public async Task Create_categoryDeletedMeanwhile_failsOnCategoryId()
    {
        _budgets.FailOnSave = Violation("23503", "fk_budgets_category");

        var act = () => _service.CreateAsync(1, new NewBudget(December, 1, 100m));

        await act.Should().ThrowAsync<BudgetValidationException>();
    }

    [Fact]
    public async Task Create_categoryArchivedMeanwhile_becomesCategoryArchived()
    {
        _budgets.FailOnSave = Violation("23514", "trg_budgets_category_active");

        var act = () => _service.CreateAsync(1, new NewBudget(December, 1, 100m));

        await act.Should().ThrowAsync<CategoryArchivedException>();
    }

    [Fact]
    public async Task Copy_categoryArchivedMeanwhile_becomesCategoryArchived()
    {
        GivenBudget(1, 100m);
        _budgets.FailOnSave = Violation("23514", "trg_budgets_category_active");

        var act = () => _service.CopyAsync(1, new BudgetCopy(December, January));

        await act.Should().ThrowAsync<CategoryArchivedException>();
    }

    [Fact]
    public async Task Create_otherCheckViolation_isNotHidden()
    {
        _budgets.FailOnSave = Violation("23514", "chk_budgets_amount_positive");

        var act = () => _service.CreateAsync(1, new NewBudget(December, 1, 100m));

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task ChangeAmount_ofAnotherUsersBudget_isNotFound()
    {
        GivenBudget(1, 100m, userId: 2);

        var act = () => _service.ChangeAmountAsync(1, 0, 200m);

        await act.Should().ThrowAsync<BudgetNotFoundException>();
        _budgets.Items.Single().Amount.Should().Be(100m);
    }

    [Fact]
    public async Task Copy_skipsExistingAndArchived()
    {
        GivenBudget(1, 100m);
        GivenBudget(2, 200m);
        GivenBudget(3, 300m);
        GivenBudget(1, 150m, January);

        var result = await _service.CopyAsync(1, new BudgetCopy(December, January));

        result.Should().Be(new BudgetCopyResult(1, 2));
        var january = _budgets.Items.Where(b => b.Month == January.FirstDay).ToList();
        january.Select(b => b.CategoryId).Should().Equal(1L, 2L);
        january.Select(b => b.Amount).Should().Equal(150m, 200m);
    }

    [Fact]
    public async Task Copy_toTheSameMonth_isRejected()
    {
        var act = () => _service.CopyAsync(1, new BudgetCopy(December, December));

        await act.Should().ThrowAsync<BudgetValidationException>();
    }
}
