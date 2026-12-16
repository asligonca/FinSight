using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.Modules.Finance.Services.Import.Statements;

namespace FinSight.Modules.Finance.Services.Import;

internal static class ImportFileReader
{
    internal const string FileRequired = "File is required";
    internal const string FileTooLarge = "File must be at most 1 MB";
    internal const string PdfTooLarge = "PDF must be at most 5 MB";
    internal const string ImageNotSupported = "Photos are not supported; upload a PDF, Excel or CSV file";
    internal const string FileUnreadable = "File could not be read as CSV";
    internal const string ExcelUnreadable = "File could not be read as Excel";
    internal const string ExcelTooLarge = "Excel file must be at most 5 MB";
    internal const string MissingColumns = "Required columns: date, amount";
    internal const string TooManyRows = "File can have at most 1000 rows";

    public static ImportFile Read(byte[] content)
    {
        if (content.Length == 0)
        {
            throw Invalid(FileRequired);
        }
        if (LooksLikeImage(content))
        {
            throw Invalid(ImageNotSupported);
        }
        if (PdfStatementTextExtractor.LooksLikePdf(content))
        {
            return ReadPdf(content);
        }
        if (ExcelFile.LooksLikeExcel(content))
        {
            return ReadExcel(content);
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

    private static ImportFile ReadExcel(byte[] content)
    {
        if (content.Length > FinanceLimits.ImportMaxDocumentBytes)
        {
            throw Invalid(ExcelTooLarge);
        }
        var (columns, rows) = ExcelFile.Read(content) ?? throw Invalid(ExcelUnreadable);
        if (columns is null)
        {
            throw Invalid(MissingColumns);
        }
        if (rows.Count == 0)
        {
            throw Invalid(ExcelUnreadable);
        }
        if (rows.Count > FinanceLimits.ImportMaxRows)
        {
            throw Invalid(TooManyRows);
        }
        return new ImportFile(columns, rows);
    }

    private static ImportFile ReadPdf(byte[] content)
    {
        if (content.Length > FinanceLimits.ImportMaxDocumentBytes)
        {
            throw Invalid(PdfTooLarge);
        }
        var (file, error) = BankStatementFile.Read(content);
        if (file is null)
        {
            throw Invalid(error!);
        }
        if (file.Rows.Count > FinanceLimits.ImportMaxRows)
        {
            throw Invalid(TooManyRows);
        }
        return file;
    }

    private static bool LooksLikeImage(ReadOnlySpan<byte> content)
        => content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) // PNG
            || content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) // JPEG
            || content.StartsWith("GIF8"u8)
            || (content.Length >= 12 && content[..4].SequenceEqual("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8))
            || (content.Length >= 12 && content[4..8].SequenceEqual("ftyp"u8) && (content[8..12].SequenceEqual("heic"u8) || content[8..12].SequenceEqual("mif1"u8)));

    private static TransactionValidationException Invalid(string message) => TransactionValidationException.For("file", message);
}
