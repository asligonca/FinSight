namespace FinSight.Modules.Finance.Services.Import;

internal sealed record ImportFile(ImportColumns Columns, IReadOnlyList<CsvRecord> Rows);
