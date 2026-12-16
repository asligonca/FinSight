using System.Globalization;
using System.Text.Json;
using FinSight.Modules.Budget.Dtos;
using FinSight.Modules.Budget.Exceptions;
using FinSight.SharedKernel.Text;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Budget.Controllers;

public sealed class BudgetRequestParser
{
    internal const string MonthRequired = "Month is required";
    internal const string MonthFormat = "Month must be in YYYY-MM format";
    internal const string CategoryRequired = "Category is required";
    internal const string MustBePositiveInteger = "Must be a positive integer";
    internal const string AmountRequired = "Amount is required";
    internal const string AmountNotNumber = "Amount must be a number";
    internal const string AmountNotPositive = "Amount must be greater than 0";
    internal const string AmountTooManyDecimals = "Amount can have at most 2 decimal places";
    internal const string AmountTooLarge = "Amount is too large";

    public YearMonth ParseMonth(string? month)
    {
        if (string.IsNullOrEmpty(month))
        {
            throw BudgetValidationException.For("month", MonthRequired);
        }
        return YearMonth.TryParse(month, out var parsed) ? parsed : throw BudgetValidationException.For("month", MonthFormat);
    }

    public NewBudget ParseCreate(JsonElement body)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var fields = Read(body, errors, "month", "categoryId", "amount");
        var month = ParseMonthField(fields, "month", errors);
        var categoryId = ParseCategoryId(fields, errors);
        var amount = ParseAmount(fields, errors);
        ThrowIfAny(errors);
        return new NewBudget(month, categoryId, amount);
    }

    public decimal ParseAmountChange(JsonElement body)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var amount = ParseAmount(Read(body, errors, "amount"), errors);
        ThrowIfAny(errors);
        return amount;
    }

    public BudgetCopy ParseCopy(JsonElement body)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var fields = Read(body, errors, "from", "to");
        var from = ParseMonthField(fields, "from", errors);
        var to = ParseMonthField(fields, "to", errors);
        ThrowIfAny(errors);
        return new BudgetCopy(from, to);
    }

    private static Dictionary<string, JsonElement> Read(JsonElement body, Dictionary<string, List<string>> errors, params string[] known)
    {
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (name, value) in JsonBody.Fields(body))
        {
            if (!known.Contains(name, StringComparer.Ordinal))
            {
                JsonBody.AddError(errors, name, JsonBody.UnknownField);
            }
            else if (value.ValueKind != JsonValueKind.Null)
            {
                fields[name] = value;
            }
        }
        return fields;
    }

    private static YearMonth ParseMonthField(Dictionary<string, JsonElement> fields, string field, Dictionary<string, List<string>> errors)
    {
        if (!fields.TryGetValue(field, out var value))
        {
            JsonBody.AddError(errors, field, MonthRequired);
            return default;
        }
        if (value.ValueKind != JsonValueKind.String || !YearMonth.TryParse(value.GetString(), out var month))
        {
            JsonBody.AddError(errors, field, MonthFormat);
            return default;
        }
        return month;
    }

    private static long ParseCategoryId(Dictionary<string, JsonElement> fields, Dictionary<string, List<string>> errors)
    {
        if (!fields.TryGetValue("categoryId", out var value))
        {
            JsonBody.AddError(errors, "categoryId", CategoryRequired);
            return 0;
        }
        var id = 0L;
        var valid = value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out id),
            JsonValueKind.String => long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out id),
            _ => false,
        };
        if (!valid || id <= 0)
        {
            JsonBody.AddError(errors, "categoryId", MustBePositiveInteger);
            return 0;
        }
        return id;
    }

    private static decimal ParseAmount(Dictionary<string, JsonElement> fields, Dictionary<string, List<string>> errors)
    {
        if (!fields.TryGetValue("amount", out var value))
        {
            JsonBody.AddError(errors, "amount", AmountRequired);
            return 0m;
        }

        var text = value.ValueKind switch
        {
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.String => value.GetString(),
            _ => null,
        };
        var style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint
                    | (value.ValueKind == JsonValueKind.Number ? NumberStyles.AllowExponent : NumberStyles.None);
        if (!decimal.TryParse(text, style, CultureInfo.InvariantCulture, out var amount))
        {
            var tooLarge = double.TryParse(text, style, CultureInfo.InvariantCulture, out var approximate) && approximate > 0;
            JsonBody.AddError(errors, "amount", tooLarge ? AmountTooLarge : AmountNotNumber);
            return 0m;
        }

        var problem = amount switch
        {
            <= 0 => AmountNotPositive,
            > BudgetLimits.MaxAmount => AmountTooLarge,
            _ when decimal.Round(amount, 2) != amount => AmountTooManyDecimals,
            _ => null,
        };
        if (problem is not null)
        {
            JsonBody.AddError(errors, "amount", problem);
            return 0m;
        }
        return decimal.Round(amount, 2);
    }

    private static void ThrowIfAny(Dictionary<string, List<string>> errors)
    {
        if (errors.Count > 0)
        {
            throw new BudgetValidationException(errors);
        }
    }
}
