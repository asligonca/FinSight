namespace FinSight.Modules.Finance.Services.Import.Statements;

/// <summary>A transaction read from a statement. A negative amount is spending, a positive one money in (a refund).</summary>
internal sealed record StatementRow(DateOnly OccurredOn, decimal SignedAmount, string Description);
