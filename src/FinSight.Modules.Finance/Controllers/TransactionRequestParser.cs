using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.SharedKernel.Text;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Finance.Controllers;

public sealed partial class TransactionRequestParser(TimeProvider timeProvider)
{
    internal const string AmountRequired = "Amount is required";
    internal const string AmountNotNumber = "Amount must be a number";
    internal const string AmountNotPositive = "Amount must be greater than 0";
    internal const string AmountTooManyDecimals = "Amount can have at most 2 decimal places";
    internal const string AmountTooLarge = "Amount is too large";
    internal const string DateRequired = "Date is required";
    internal const string DateFormat = "Date must be in YYYY-MM-DD format";
    internal const string DateTooOld = "Date must be on or after 1900-01-01";
    internal const string DateTooFar = "Date can be at most one year in the future";
    internal const string CategoryRequired = "Category is required";
    internal const string MustBePositiveInteger = "Must be a positive integer";
    internal const string DescriptionTooLong = "Description must be at most 200 characters";
    internal const string RangeReversed = "Must be on or before 'to'";
    internal const string SearchTooLong = "Search must be at most 100 characters";
    internal const string PageInvalid = "Page must be a positive integer";
    internal const string PageSizeInvalid = "Page size must be between 1 and 100";
    internal const string MonthRequired = "Month is required";
    internal const string MonthFormat = "Month must be in YYYY-MM format";
    internal const string BodyEmpty = "At least one field is required";

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IsoMonth();

    [GeneratedRegex(@"^[+-]?[0-9]+(\.[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainDecimal();

    [GeneratedRegex(@"^[0-9]{1,18}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();

    public NewTransaction ParseCreate(JsonElement body)
    {
        var errors = NewErrors();
        CategoryType? type = null;
        decimal? amount = null;
        DateOnly? occurredOn = null;
        long? categoryId = null;
        string? description = null;
        long? cardId = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (field, value) in JsonBody.Fields(body))
        {
            seen.Add(field);
            switch (field)
            {
                case "type":
                    type = CategoryRequestParser.ParseType(value, errors);
                    break;
                case "amount":
                    amount = ParseAmount(value, errors);
                    break;
                case "occurredOn":
                    occurredOn = ParseOccurredOn(value, errors);
                    break;
                case "categoryId":
                    categoryId = ParseCategoryId(value, errors);
                    break;
                case "description":
                    description = ParseDescription(value, errors).Value;
                    break;
                case "cardId":
                    cardId = CardRequestParser.ParseCardId(value, errors).Value;
                    break;
                default:
                    JsonBody.AddError(errors, field, JsonBody.UnknownField);
                    break;
            }
        }

        RequireWhenMissing(seen, "type", CategoryRequestParser.TypeRequired, errors);
        RequireWhenMissing(seen, "amount", AmountRequired, errors);
        RequireWhenMissing(seen, "occurredOn", DateRequired, errors);
        RequireWhenMissing(seen, "categoryId", CategoryRequired, errors);
        ThrowIfAny(errors);
        return new NewTransaction(type!.Value, amount!.Value, occurredOn!.Value, categoryId!.Value, description, cardId);
    }

    public TransactionUpdate ParseUpdate(JsonElement body)
    {
        var errors = NewErrors();
        TransactionUpdate.Change<CategoryType>? type = null;
        TransactionUpdate.Change<decimal>? amount = null;
        TransactionUpdate.Change<DateOnly>? occurredOn = null;
        TransactionUpdate.Change<long>? categoryId = null;
        TransactionUpdate.Change<string?>? description = null;
        TransactionUpdate.Change<long?>? cardId = null;
        var fields = JsonBody.Fields(body);

        if (fields.Count == 0)
        {
            JsonBody.AddError(errors, "body", BodyEmpty);
        }

        foreach (var (field, value) in fields)
        {
            switch (field)
            {
                case "type":
                    type = CategoryRequestParser.ParseType(value, errors) is { } t ? new TransactionUpdate.Change<CategoryType>(t) : null;
                    break;
                case "amount":
                    amount = ParseAmount(value, errors) is { } a ? new TransactionUpdate.Change<decimal>(a) : null;
                    break;
                case "occurredOn":
                    occurredOn = ParseOccurredOn(value, errors) is { } d ? new TransactionUpdate.Change<DateOnly>(d) : null;
                    break;
                case "categoryId":
                    categoryId = ParseCategoryId(value, errors) is { } c ? new TransactionUpdate.Change<long>(c) : null;
                    break;
                case "description":
                    var text = ParseDescription(value, errors);
                    description = text.Valid ? new TransactionUpdate.Change<string?>(text.Value) : null;
                    break;
                case "cardId":
                    var card = CardRequestParser.ParseCardId(value, errors);
                    cardId = card.Valid ? new TransactionUpdate.Change<long?>(card.Value) : null;
                    break;
                default:
                    JsonBody.AddError(errors, field, JsonBody.UnknownField);
                    break;
            }
        }

        ThrowIfAny(errors);
        return new TransactionUpdate(type, amount, occurredOn, categoryId, description, cardId);
    }

    public TransactionListQuery ParseListQuery(string? from, string? to, string? type, string? categoryId, string? q, string? page, string? pageSize, string? cardId = null)
    {
        var errors = NewErrors();
        var fromDate = ParseQueryDate(from, "from", errors);
        var toDate = ParseQueryDate(to, "to", errors);
        if (fromDate is { } f && toDate is { } t && f > t)
        {
            JsonBody.AddError(errors, "from", RangeReversed);
        }

        CategoryType? parsedType = null;
        if (type is not null)
        {
            if (Enum.GetNames<CategoryType>().Contains(type, StringComparer.Ordinal))
            {
                parsedType = Enum.Parse<CategoryType>(type);
            }
            else
            {
                JsonBody.AddError(errors, "type", CategoryRequestParser.TypeInvalid);
            }
        }

        long? parsedCategory = null;
        if (categoryId is not null)
        {
            parsedCategory = ParsePositiveLong(categoryId);
            if (parsedCategory is null)
            {
                JsonBody.AddError(errors, "categoryId", MustBePositiveInteger);
            }
        }

        long? parsedCard = null;
        if (cardId is not null)
        {
            parsedCard = ParsePositiveLong(cardId);
            if (parsedCard is null)
            {
                JsonBody.AddError(errors, "cardId", MustBePositiveInteger);
            }
        }

        string? search = null;
        if (q is not null)
        {
            var trimmed = TextNormalizer.Trim(q);
            if (trimmed.Length > FinanceLimits.SearchMax)
            {
                JsonBody.AddError(errors, "q", SearchTooLong);
            }
            else if (trimmed.Length > 0)
            {
                search = trimmed;
            }
        }

        var parsedPage = 1L;
        if (page is not null)
        {
            if (ParsePositiveLong(page) is { } p)
            {
                parsedPage = p;
            }
            else
            {
                JsonBody.AddError(errors, "page", PageInvalid);
            }
        }

        var parsedSize = (long)FinanceLimits.DefaultPageSize;
        if (pageSize is not null)
        {
            if (ParsePositiveLong(pageSize) is { } s && s <= FinanceLimits.MaxPageSize)
            {
                parsedSize = s;
            }
            else
            {
                JsonBody.AddError(errors, "pageSize", PageSizeInvalid);
            }
        }

        if (!errors.ContainsKey("page") && !errors.ContainsKey("pageSize") && (parsedPage - 1) * parsedSize > int.MaxValue)
        {
            JsonBody.AddError(errors, "page", PageInvalid);
        }

        ThrowIfAny(errors);
        return new TransactionListQuery(fromDate, toDate, parsedType, parsedCategory, search, (int)parsedPage, (int)parsedSize, parsedCard);
    }

    public SummaryMonth ParseSummaryMonth(string? month)
    {
        if (string.IsNullOrEmpty(month))
        {
            throw TransactionValidationException.For("month", MonthRequired);
        }
        if (!IsoMonth().IsMatch(month))
        {
            throw TransactionValidationException.For("month", MonthFormat);
        }
        var year = int.Parse(month.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture);
        var number = int.Parse(month.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture);
        if (year < 1900 || number < 1 || number > 12)
        {
            throw TransactionValidationException.For("month", MonthFormat);
        }
        return new SummaryMonth(year, number);
    }

    private DateOnly Today() => DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

    internal static long? ParseCategoryId(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            JsonBody.AddError(errors, "categoryId", CategoryRequired);
            return null;
        }
        long? id = value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out var number) && number > 0 ? number : null,
            JsonValueKind.String => ParsePositiveLong(value.GetString()!),
            _ => null,
        };
        if (id is null)
        {
            JsonBody.AddError(errors, "categoryId", MustBePositiveInteger);
        }
        return id;
    }

    internal static decimal? ParseAmount(JsonElement value, Dictionary<string, List<string>> errors)
    {
        decimal amount;
        switch (value.ValueKind)
        {
            case JsonValueKind.Null:
                JsonBody.AddError(errors, "amount", AmountRequired);
                return null;
            case JsonValueKind.Number when value.TryGetDecimal(out amount):
                break;
            case JsonValueKind.Number:
                var approximate = value.GetDouble();
                JsonBody.AddError(errors, "amount", approximate <= 0 ? AmountNotPositive : approximate >= (double)FinanceLimits.MaxAmount ? AmountTooLarge : AmountTooManyDecimals);
                return null;
            case JsonValueKind.String when PlainDecimal().IsMatch(value.GetString()!):
                if (!decimal.TryParse(value.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount))
                {
                    JsonBody.AddError(errors, "amount", AmountTooLarge);
                    return null;
                }
                break;
            default:
                JsonBody.AddError(errors, "amount", AmountNotNumber);
                return null;
        }

        if (amount <= 0)
        {
            JsonBody.AddError(errors, "amount", AmountNotPositive);
            return null;
        }
        if (decimal.Round(amount, 2) != amount)
        {
            JsonBody.AddError(errors, "amount", AmountTooManyDecimals);
            return null;
        }
        if (amount > FinanceLimits.MaxAmount)
        {
            JsonBody.AddError(errors, "amount", AmountTooLarge);
            return null;
        }
        return decimal.Round(amount, 2);
    }

    internal DateOnly? ParseOccurredOn(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            JsonBody.AddError(errors, "occurredOn", DateRequired);
            return null;
        }
        if (value.ValueKind != JsonValueKind.String || !TryParseDate(value.GetString()!, out var date))
        {
            JsonBody.AddError(errors, "occurredOn", DateFormat);
            return null;
        }
        if (date < FinanceLimits.MinDate)
        {
            JsonBody.AddError(errors, "occurredOn", DateTooOld);
            return null;
        }
        if (date > Today().AddYears(FinanceLimits.MaxFutureYears))
        {
            JsonBody.AddError(errors, "occurredOn", DateTooFar);
            return null;
        }
        return date;
    }

    internal static (bool Valid, string? Value) ParseDescription(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (!JsonBody.TryReadText(value, "description", errors, out var text))
        {
            return (false, null);
        }
        if (text is not null && text.Length > FinanceLimits.DescriptionMax)
        {
            JsonBody.AddError(errors, "description", DescriptionTooLong);
            return (false, null);
        }
        return (true, text);
    }

    private static DateOnly? ParseQueryDate(string? text, string field, Dictionary<string, List<string>> errors)
    {
        if (text is null)
        {
            return null;
        }
        if (!TryParseDate(text, out var date))
        {
            JsonBody.AddError(errors, field, DateFormat);
            return null;
        }
        return date;
    }

    internal static long? ParsePositiveLong(string text)
        => Digits().IsMatch(text) && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : null;

    private static bool TryParseDate(string text, out DateOnly date)
    {
        date = default;
        return IsoDate().IsMatch(text)
               && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static void RequireWhenMissing(HashSet<string> seen, string field, string message, Dictionary<string, List<string>> errors)
    {
        if (!seen.Contains(field))
        {
            JsonBody.AddError(errors, field, message);
        }
    }

    private static Dictionary<string, List<string>> NewErrors() => new(StringComparer.Ordinal);

    private static void ThrowIfAny(Dictionary<string, List<string>> errors)
    {
        if (errors.Count > 0)
        {
            throw new TransactionValidationException(errors);
        }
    }
}
