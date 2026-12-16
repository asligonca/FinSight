namespace FinSight.Modules.Finance.Dtos;

public sealed record NewImport(string FileName, IReadOnlyList<NewImportRow> Rows, long? CardId = null);
