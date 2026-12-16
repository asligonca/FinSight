using System.Globalization;
using System.Text;
using ExcelDataReader;

namespace FinSight.Modules.Finance.Services.Import;

/// <summary>
/// Reads .xlsx and old .xls workbooks into the same rows a CSV gives. Banks often put a title above the table,
/// so the header is the first row (of the first sheet that has one) naming a date and an amount column.
/// </summary>
internal static class ExcelFile
{
    private const int HeaderSearchRows = 30;

    static ExcelFile() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static bool LooksLikeExcel(ReadOnlySpan<byte> content)
        => content.StartsWith("PK\u0003\u0004"u8) // .xlsx (zip)
            || content.StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]); // .xls (OLE)

    /// <returns>The header and data rows, or null when the workbook can't be read; columns null when no sheet has a date and amount header.</returns>
    public static (ImportColumns? Columns, List<CsvRecord> Rows)? Read(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var reader = ExcelReaderFactory.CreateReader(stream);
            do
            {
                var sheet = new List<CsvRecord>();
                var line = 0;
                while (reader.Read())
                {
                    line++;
                    var cells = new List<string>(reader.FieldCount);
                    for (var i = 0; i < reader.FieldCount; i++)
                    {
                        cells.Add(Text(reader.GetValue(i)));
                    }
                    sheet.Add(new CsvRecord(line, cells));
                }

                foreach (var (record, index) in sheet.Take(HeaderSearchRows).Select((r, i) => (r, i)))
                {
                    if (ImportColumns.Find(record.Cells) is { } columns)
                    {
                        return (columns, sheet.Skip(index + 1).Where(r => !r.IsBlank).ToList());
                    }
                }
            }
            while (reader.NextResult());
            return (null, []);
        }
        catch (Exception e) when (e is ExcelDataReader.Exceptions.ExcelReaderException or InvalidDataException or NotSupportedException or IOException or ArgumentException or FormatException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            return null;
        }
    }

    private static string Text(object? value) => value switch
    {
        null => string.Empty,
        DateTime date => date.ToString(date.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        double number => ((decimal)number).ToString(CultureInfo.InvariantCulture),
        string text => RepairMojibake(text),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Some banks write UTF-8 text as if it were Windows-1252 ("AÃ§Ä±klama"); this turns it back into "Açıklama".</summary>
    internal static string RepairMojibake(string text)
    {
        if (text.IndexOfAny(['Ã', 'Ä', 'Å']) < 0)
        {
            return text;
        }
        try
        {
            var bytes = Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetBytes(text);
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (Exception e) when (e is EncoderFallbackException or DecoderFallbackException)
        {
            return text;
        }
    }
}
