namespace FinSight.Modules.Finance.Dtos;

/// <summary>
/// What happened on a card since its amounts were last entered by hand.
/// Net is income minus expenses of the linked transactions that count (see CardActivityRule).
/// </summary>
internal sealed record CardActivity(decimal Net, int TransactionCount, decimal SpentThisMonth)
{
    public static readonly CardActivity None = new(0m, 0, 0m);
}
