namespace FinSight.Modules.Finance.Services.Import;

/// <param name="Bank">The bank, when the file was a PDF statement.</param>
/// <param name="CardLastFour">The last four digits of the card printed on the statement, when found.</param>
internal sealed record ImportFile(ImportColumns Columns, IReadOnlyList<CsvRecord> Rows, string? Bank = null, string? CardLastFour = null);
