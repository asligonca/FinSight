using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;

namespace FinSight.Modules.Finance.Services.Import;

internal static class ImportFileReader
{
    internal const string FileRequired = "File is required";
    internal const string FileTooLarge = "File must be at most 1 MB";
    internal const string FileUnreadable = "File could not be read as CSV";
    internal const string MissingColumns = "Required columns: date, amount";
    internal const string TooManyRows = "File can have at most 1000 rows";

    public static ImportFile Read(byte[] content)
    {
        if (content.Length == 0)
        {
            throw Invalid(FileRequired);
        }
        if (content.Length > FinanceLimits.ImportMaxFileBytes)
        {
            throw Invalid(FileTooLarge);
        }

        string text;
        try
        {
            text = CsvText.Decode(content);
        }
        catch (ArgumentException)
        {
            throw Invalid(FileUnreadable);
        }

        var records = CsvReader.Parse(text).Records.Where(r => !r.IsBlank).ToList();
        if (records.Count < 2)
        {
            throw Invalid(FileUnreadable);
        }
        var columns = ImportColumns.Find(records[0].Cells) ?? throw Invalid(MissingColumns);
        var rows = records.Skip(1).ToList();
        if (rows.Count > FinanceLimits.ImportMaxRows)
        {
            throw Invalid(TooManyRows);
        }
        return new ImportFile(columns, rows);
    }

    private static TransactionValidationException Invalid(string message) => TransactionValidationException.For("file", message);
}
