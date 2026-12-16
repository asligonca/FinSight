using FinSight.Modules.Budget.Dtos;
using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Budget.Entities;

internal sealed class Budget
{
    private Budget()
    {
    }

    private Budget(long userId, long categoryId, YearMonth month, decimal amount)
    {
        UserId = userId;
        CategoryId = categoryId;
        CategoryType = CategoryType.EXPENSE;
        Month = month.FirstDay;
        ChangeAmount(amount);
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public long CategoryId { get; private set; }

    public CategoryType CategoryType { get; private set; }

    public DateOnly Month { get; private set; }

    public decimal Amount { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Budget Create(long userId, long categoryId, YearMonth month, decimal amount)
        => new(userId, categoryId, month, amount);

    public void ChangeAmount(decimal amount)
    {
        if (amount <= 0 || amount > BudgetLimits.MaxAmount || decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentException("bütçe tutarı geçersiz", nameof(amount));
        }
        Amount = amount;
    }

    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is Budget other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(Budget).GetHashCode();
}
