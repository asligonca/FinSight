using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Services;

namespace FinSight.UnitTests.Support;

internal sealed class FakeFinance : ICategoryService, ITransactionService
{
    private readonly List<CategoryResponse> _categories = [];
    private readonly List<(string Month, long CategoryId, decimal Amount)> _entries = [];

    public List<string> RequestedMonths { get; } = [];

    public FakeFinance Category(long id, string name, CategoryType type = CategoryType.EXPENSE, bool archived = false)
    {
        _categories.Add(new CategoryResponse(id, name, type, "#F57C00", "cart", archived, DateTimeOffset.UnixEpoch));
        return this;
    }

    public FakeFinance Spend(string month, long categoryId, decimal amount)
    {
        _entries.Add((month, categoryId, amount));
        return this;
    }

    public Task<MonthlySummary> GetMonthlySummaryAsync(long userId, int year, int month, CancellationToken cancellationToken = default)
    {
        var key = $"{year:D4}-{month:D2}";
        RequestedMonths.Add(key);
        var rows = _entries.Where(e => e.Month == key).ToList();
        var byCategory = rows.GroupBy(e => e.CategoryId)
            .Select(g => (Category: _categories.Single(c => c.Id == g.Key), Total: g.Sum(e => e.Amount), Count: g.Count()))
            .Select(g => new CategorySummary(g.Category.Id, g.Category.Name, g.Category.Color, g.Category.Icon, g.Category.Type, g.Total, g.Count, 0m))
            .ToList();
        var income = byCategory.Where(c => c.Type == CategoryType.INCOME).Sum(c => c.Total);
        var expense = byCategory.Where(c => c.Type == CategoryType.EXPENSE).Sum(c => c.Total);
        return Task.FromResult(new MonthlySummary(key, income, expense, income - expense, rows.Count, byCategory, new PreviousMonthTotals(0m, 0m)));
    }

    public Task<IReadOnlyList<CategoryResponse>> ListAsync(long userId, CategoryListQuery query, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<CategoryResponse>>(_categories
            .Where(c => (query.Type is null || c.Type == query.Type) && (query.IncludeArchived || !c.Archived))
            .ToList());

    public Task<CategoryResponse?> FindAsync(long userId, long categoryId, CancellationToken cancellationToken = default)
        => Task.FromResult(_categories.FirstOrDefault(c => c.Id == categoryId));

    public async Task<CategoryResponse> GetAsync(long userId, long categoryId, CancellationToken cancellationToken = default)
        => await FindAsync(userId, categoryId, cancellationToken) ?? throw new CategoryNotFoundException(categoryId);

    Task<CategoryResponse> ICategoryService.CreateAsync(long userId, NewCategory category, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<CategoryResponse> ICategoryService.UpdateAsync(long userId, long categoryId, CategoryUpdate update, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task ICategoryService.ArchiveAsync(long userId, long categoryId, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task ICategoryService.UnarchiveAsync(long userId, long categoryId, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task ICategoryService.DeleteAsync(long userId, long categoryId, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<TransactionPage> ITransactionService.ListAsync(long userId, TransactionListQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<TransactionResponse> ITransactionService.GetAsync(long userId, long transactionId, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<TransactionResponse> ITransactionService.CreateAsync(long userId, NewTransaction transaction, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<TransactionResponse> ITransactionService.UpdateAsync(long userId, long transactionId, TransactionUpdate update, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task ITransactionService.DeleteAsync(long userId, long transactionId, CancellationToken cancellationToken) => throw new NotSupportedException();
}
