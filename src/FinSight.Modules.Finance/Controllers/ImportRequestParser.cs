using System.Globalization;
using System.Text.Json;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Finance.Controllers;

public sealed class ImportRequestParser(TransactionRequestParser transactionParser)
{
    internal const string FileNameRequired = "File name is required";
    internal const string FileNameTooLong = "File name must be at most 255 characters";
    internal const string RowsInvalid = "Must contain between 1 and 1000 rows";
    internal const string RowInvalid = "Must be an object";
    internal const string LineInvalid = "Must be a positive integer";
    internal const string LineRequired = "Line is required";

    public NewImport ParseImport(JsonElement body)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        string? fileName = null;
        var rows = new List<NewImportRow>();
        long? cardId = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (field, value) in JsonBody.Fields(body))
        {
            seen.Add(field);
            switch (field)
            {
                case "fileName":
                    fileName = ParseFileName(value, errors);
                    break;
                case "rows":
                    ParseRows(value, rows, errors);
                    break;
                case "cardId":
                    cardId = CardRequestParser.ParseCardId(value, errors).Value;
                    break;
                default:
                    JsonBody.AddError(errors, field, JsonBody.UnknownField);
                    break;
            }
        }

        if (!seen.Contains("fileName"))
        {
            JsonBody.AddError(errors, "fileName", FileNameRequired);
        }
        if (!seen.Contains("rows"))
        {
            JsonBody.AddError(errors, "rows", RowsInvalid);
        }
        if (errors.Count > 0)
        {
            throw new TransactionValidationException(errors);
        }
        return new NewImport(fileName!, rows, cardId);
    }

    public long? ParsePreviewCardId(string? cardId)
    {
        if (string.IsNullOrEmpty(cardId))
        {
            return null;
        }
        return TransactionRequestParser.ParsePositiveLong(cardId)
            ?? throw TransactionValidationException.For("cardId", TransactionRequestParser.MustBePositiveInteger);
    }

    private static string? ParseFileName(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (!JsonBody.TryReadText(value, "fileName", errors, out var text))
        {
            return null;
        }
        if (text is null)
        {
            JsonBody.AddError(errors, "fileName", FileNameRequired);
            return null;
        }
        if (text.Length > FinanceLimits.ImportFileNameMax)
        {
            JsonBody.AddError(errors, "fileName", FileNameTooLong);
            return null;
        }
        return text;
    }

    private void ParseRows(JsonElement value, List<NewImportRow> rows, Dictionary<string, List<string>> errors)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < 1 || value.GetArrayLength() > FinanceLimits.ImportMaxRows)
        {
            JsonBody.AddError(errors, "rows", RowsInvalid);
            return;
        }

        var index = 0;
        foreach (var element in value.EnumerateArray())
        {
            var prefix = "rows[" + index.ToString(CultureInfo.InvariantCulture) + "]";
            var rowErrors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var row = ParseRow(element, rowErrors);
            if (rowErrors.Count == 0 && row is not null)
            {
                rows.Add(row);
            }
            foreach (var (field, messages) in rowErrors)
            {
                errors[field.Length == 0 ? prefix : prefix + "." + field] = messages;
            }
            index++;
        }
    }

    private NewImportRow? ParseRow(JsonElement element, Dictionary<string, List<string>> errors)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            JsonBody.AddError(errors, string.Empty, RowInvalid);
            return null;
        }

        int? line = null;
        CategoryType? type = null;
        decimal? amount = null;
        DateOnly? occurredOn = null;
        long? categoryId = null;
        string? description = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (field, value) in JsonBody.Fields(element))
        {
            seen.Add(field);
            switch (field)
            {
                case "line":
                    line = ParseLine(value, errors);
                    break;
                case "type":
                    type = CategoryRequestParser.ParseType(value, errors);
                    break;
                case "amount":
                    amount = TransactionRequestParser.ParseAmount(value, errors);
                    break;
                case "occurredOn":
                    occurredOn = transactionParser.ParseOccurredOn(value, errors);
                    break;
                case "categoryId":
                    categoryId = TransactionRequestParser.ParseCategoryId(value, errors);
                    break;
                case "description":
                    description = TransactionRequestParser.ParseDescription(value, errors).Value;
                    break;
                default:
                    JsonBody.AddError(errors, field, JsonBody.UnknownField);
                    break;
            }
        }

        RequireWhenMissing(seen, "line", LineRequired, errors);
        RequireWhenMissing(seen, "type", CategoryRequestParser.TypeRequired, errors);
        RequireWhenMissing(seen, "amount", TransactionRequestParser.AmountRequired, errors);
        RequireWhenMissing(seen, "occurredOn", TransactionRequestParser.DateRequired, errors);
        RequireWhenMissing(seen, "categoryId", TransactionRequestParser.CategoryRequired, errors);
        if (errors.Count > 0)
        {
            return null;
        }
        return new NewImportRow(line!.Value, type!.Value, amount!.Value, occurredOn!.Value, categoryId!.Value, description);
    }

    private static int? ParseLine(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var line) && line > 0)
        {
            return line;
        }
        JsonBody.AddError(errors, "line", LineInvalid);
        return null;
    }

    private static void RequireWhenMissing(HashSet<string> seen, string field, string message, Dictionary<string, List<string>> errors)
    {
        if (!seen.Contains(field))
        {
            JsonBody.AddError(errors, field, message);
        }
    }
}
