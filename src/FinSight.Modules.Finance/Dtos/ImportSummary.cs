namespace FinSight.Modules.Finance.Dtos;

public sealed record ImportSummary(long Id, string FileName, int RowCount, DateTimeOffset CreatedAt);
