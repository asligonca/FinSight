using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Finance.Services.Import;

internal static class ImportRowParser
{
    internal const string DateUnreadable = "Date could not be read";
    internal const string AmountUnreadable = "Amount could not be read";
    internal const string TypeUnreadable = "Type could not be read";

    public static ParsedImportRow Parse(CsvRecord record, ImportColumns columns, DateOnly today)
    {
        var errors = new List<string>();
        var date = ParseDate(Cell(record, columns.Date), today, errors);
        var signed = ParseAmount(Cell(record, columns.Amount), errors, out var amount);
        var type = ParseType(columns.Type is { } typeIndex ? Cell(record, typeIndex) : string.Empty, signed, errors);
        var description = ParseDescription(columns.Description is { } descriptionIndex ? Cell(record, descriptionIndex) : string.Empty, errors);
        var categoryName = columns.Category is { } categoryIndex ? Cell(record, categoryIndex) : string.Empty;
        return new ParsedImportRow(record.Line, date, amount, type, description, categoryName.Length == 0 ? null : categoryName, errors);
    }

    private static string Cell(CsvRecord record, int index)
        => index < record.Cells.Count ? TextNormalizer.Trim(record.Cells[index]) : string.Empty;

    private static DateOnly? ParseDate(string text, DateOnly today, List<string> errors)
    {
        if (!ImportValues.TryParseDate(text, out var date))
        {
            errors.Add(DateUnreadable);
            return null;
        }
        if (date < FinanceLimits.MinDate)
        {
            errors.Add(ImportMessages.DateTooOld);
            return null;
        }
        if (date > today.AddYears(FinanceLimits.MaxFutureYears))
        {
            errors.Add(ImportMessages.DateTooFar);
            return null;
        }
        return date;
    }

    private static decimal? ParseAmount(string text, List<string> errors, out decimal? absolute)
    {
        absolute = null;
        if (!ImportValues.TryParseAmount(text, out var signed))
        {
            errors.Add(AmountUnreadable);
            return null;
        }
        var value = Math.Abs(signed);
        if (value == 0)
        {
            errors.Add(ImportMessages.AmountNotPositive);
            return signed;
        }
        if (decimal.Round(value, 2) != value)
        {
            errors.Add(ImportMessages.AmountTooManyDecimals);
            return signed;
        }
        if (value > FinanceLimits.MaxAmount)
        {
            errors.Add(ImportMessages.AmountTooLarge);
            return signed;
        }
        absolute = value;
        return signed;
    }

    private static CategoryType? ParseType(string text, decimal? signedAmount, List<string> errors)
    {
        if (text.Length > 0)
        {
            if (ImportValues.ParseType(text) is { } parsed)
            {
                return parsed;
            }
            errors.Add(TypeUnreadable);
            return null;
        }
        if (signedAmount is { } signed && signed != 0)
        {
            return signed < 0 ? CategoryType.EXPENSE : CategoryType.INCOME;
        }
        return null;
    }

    private static string? ParseDescription(string text, List<string> errors)
    {
        if (text.Length == 0)
        {
            return null;
        }
        if (text.Length > FinanceLimits.DescriptionMax)
        {
            errors.Add(ImportMessages.DescriptionTooLong);
        }
        return text;
    }
}
