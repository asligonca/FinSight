using System.Globalization;

namespace FinSight.Modules.Finance.Services.Import.Statements;

/// <summary>Turns a PDF bank statement into the same rows a CSV import produces, so preview and import work unchanged.</summary>
internal static class BankStatementFile
{
    internal const string PdfUnreadable = "File could not be read as PDF";
    internal const string BankNotSupported = "This bank statement is not supported";
    internal const string NoTransactions = "No transactions were found in the statement";
    internal const string NoText = "The PDF has no readable text";

    private static readonly ImportColumns Columns = new(Date: 0, Amount: 1, Description: 2, Category: null, Type: null);

    /// <summary>Bank-specific readers first; the generic one last, for every other bank.</summary>
    internal static readonly IReadOnlyList<IBankStatementReader> Readers = [new AxessStatementReader(), new GenericStatementReader()];

    /// <returns>The rows, or the message that says why the file can't be imported.</returns>
    public static (ImportFile? File, string? Error) Read(byte[] content)
    {
        var statement = PdfStatementTextExtractor.Extract(content);
        if (statement is null)
        {
            return (null, PdfUnreadable);
        }
        if (!statement.Lines.Any())
        {
            return (null, NoText);
        }
        var reader = Readers.FirstOrDefault(r => r.CanRead(statement));
        if (reader is null)
        {
            return (null, BankNotSupported);
        }
        var rows = reader.Read(statement);
        if (rows.Count == 0)
        {
            return (null, NoTransactions);
        }
        var records = rows
            .Select((row, index) => new CsvRecord(index + 1, [
                row.OccurredOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.SignedAmount.ToString(CultureInfo.InvariantCulture),
                row.Description,
            ]))
            .ToList();
        return (new ImportFile(Columns, records, reader.BankName, reader.CardLastFour(statement)), null);
    }
}
