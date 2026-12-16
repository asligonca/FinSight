using FinSight.Modules.Finance.Dtos;

namespace FinSight.Modules.Finance.Entities;

/// <summary>
/// Decides which linked transactions move a card's balance or available limit.
/// The amounts the user enters by hand are a starting point taken at AmountsUpdatedAt.
/// A transaction counts when it was added after that moment and its date is not earlier
/// than that day, so older rows (for example an old CSV) are not counted twice.
/// Days are UTC, like the rest of the Finance module.
/// </summary>
internal static class CardActivityRule
{
    public static DateOnly StartDay(DateTimeOffset amountsUpdatedAt)
        => DateOnly.FromDateTime(amountsUpdatedAt.UtcDateTime);

    public static bool Counts(DateTimeOffset amountsUpdatedAt, DateOnly occurredOn, DateTimeOffset createdAt)
        => createdAt > amountsUpdatedAt && occurredOn >= StartDay(amountsUpdatedAt);

    public static decimal Signed(CategoryType type, decimal amount)
        => type == CategoryType.INCOME ? amount : -amount;
}
