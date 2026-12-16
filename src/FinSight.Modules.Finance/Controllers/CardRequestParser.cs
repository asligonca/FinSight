using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Finance.Controllers;

public sealed partial class CardRequestParser
{
    internal const string TypeRequired = "Type is required";
    internal const string TypeInvalid = "Type must be DEBIT or CREDIT";
    internal const string NameRequired = "Name is required";
    internal const string NameTooLong = "Name must be at most 50 characters";
    internal const string BankNameRequired = "Bank name is required";
    internal const string BankNameTooLong = "Bank name must be at most 50 characters";
    internal const string LastFourInvalid = "Last four must be exactly 4 digits";
    internal const string ColorRequired = "Color is required";
    internal const string ColorInvalid = "Color must be in #RRGGBB format";
    internal const string AmountNotNumber = "Must be a number";
    internal const string AmountTooManyDecimals = "Can have at most 2 decimal places";
    internal const string AmountTooLarge = "Amount is too large";
    internal const string BodyEmpty = "At least one field is required";

    [GeneratedRegex("^#[0-9A-Fa-f]{6}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex HexColor();

    [GeneratedRegex("^[0-9]{4}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex FourDigits();

    [GeneratedRegex(@"^[+-]?[0-9]+(\.[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainDecimal();

    public NewCard ParseCreate(JsonElement body)
    {
        var errors = NewErrors();
        CardType? type = null;
        string? name = null;
        string? bankName = null;
        string? lastFour = null;
        string? color = null;
        decimal? balance = null;
        decimal? creditLimit = null;
        decimal? availableLimit = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (field, value) in JsonBody.Fields(body))
        {
            seen.Add(field);
            switch (field)
            {
                case "type":
                    type = ParseType(value, errors);
                    break;
                case "name":
                    name = ParseText(value, "name", NameRequired, NameTooLong, errors);
                    break;
                case "bankName":
                    bankName = ParseText(value, "bankName", BankNameRequired, BankNameTooLong, errors);
                    break;
                case "lastFour":
                    lastFour = ParseLastFour(value, errors).Value;
                    break;
                case "color":
                    color = ParseColor(value, errors);
                    break;
                case "balance":
                    balance = ParseMoney(value, "balance", errors).Value;
                    break;
                case "creditLimit":
                    creditLimit = ParseMoney(value, "creditLimit", errors).Value;
                    break;
                case "availableLimit":
                    availableLimit = ParseMoney(value, "availableLimit", errors).Value;
                    break;
                default:
                    JsonBody.AddError(errors, field, JsonBody.UnknownField);
                    break;
            }
        }

        RequireWhenMissing(seen, "type", TypeRequired, errors);
        RequireWhenMissing(seen, "name", NameRequired, errors);
        RequireWhenMissing(seen, "bankName", BankNameRequired, errors);
        RequireWhenMissing(seen, "color", ColorRequired, errors);
        ThrowIfAny(errors);
        return new NewCard(type!.Value, name!, bankName!, lastFour, color!, balance, creditLimit, availableLimit);
    }

    public CardUpdate ParseUpdate(JsonElement body)
    {
        var errors = NewErrors();
        CardUpdate.Change<CardType>? type = null;
        CardUpdate.Change<string>? name = null;
        CardUpdate.Change<string>? bankName = null;
        CardUpdate.Change<string?>? lastFour = null;
        CardUpdate.Change<string>? color = null;
        CardUpdate.Change<decimal?>? balance = null;
        CardUpdate.Change<decimal?>? creditLimit = null;
        CardUpdate.Change<decimal?>? availableLimit = null;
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
                    type = ParseType(value, errors) is { } t ? new CardUpdate.Change<CardType>(t) : null;
                    break;
                case "name":
                    name = ParseText(value, "name", NameRequired, NameTooLong, errors) is { } n ? new CardUpdate.Change<string>(n) : null;
                    break;
                case "bankName":
                    bankName = ParseText(value, "bankName", BankNameRequired, BankNameTooLong, errors) is { } b ? new CardUpdate.Change<string>(b) : null;
                    break;
                case "lastFour":
                    var four = ParseLastFour(value, errors);
                    lastFour = four.Valid ? new CardUpdate.Change<string?>(four.Value) : null;
                    break;
                case "color":
                    color = ParseColor(value, errors) is { } c ? new CardUpdate.Change<string>(c) : null;
                    break;
                case "balance":
                    balance = Wrap(ParseMoney(value, "balance", errors));
                    break;
                case "creditLimit":
                    creditLimit = Wrap(ParseMoney(value, "creditLimit", errors));
                    break;
                case "availableLimit":
                    availableLimit = Wrap(ParseMoney(value, "availableLimit", errors));
                    break;
                default:
                    JsonBody.AddError(errors, field, JsonBody.UnknownField);
                    break;
            }
        }

        ThrowIfAny(errors);
        return new CardUpdate(type, name, bankName, lastFour, color, balance, creditLimit, availableLimit);
    }

    internal static (bool Valid, long? Value) ParseCardId(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return (true, null);
        }
        long? id = value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out var number) && number > 0 ? number : null,
            JsonValueKind.String => TransactionRequestParser.ParsePositiveLong(value.GetString()!),
            _ => null,
        };
        if (id is null)
        {
            JsonBody.AddError(errors, "cardId", TransactionRequestParser.MustBePositiveInteger);
            return (false, null);
        }
        return (true, id);
    }

    private static CardUpdate.Change<decimal?>? Wrap((bool Valid, decimal? Value) parsed)
        => parsed.Valid ? new CardUpdate.Change<decimal?>(parsed.Value) : null;

    private static CardType? ParseType(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (!JsonBody.TryReadText(value, "type", errors, out var text))
        {
            return null;
        }
        if (text is null)
        {
            JsonBody.AddError(errors, "type", TypeRequired);
            return null;
        }
        if (!Enum.GetNames<CardType>().Contains(text, StringComparer.Ordinal))
        {
            JsonBody.AddError(errors, "type", TypeInvalid);
            return null;
        }
        return Enum.Parse<CardType>(text);
    }

    private static string? ParseText(JsonElement value, string field, string required, string tooLong, Dictionary<string, List<string>> errors)
    {
        if (!JsonBody.TryReadText(value, field, errors, out var text))
        {
            return null;
        }
        if (text is null)
        {
            JsonBody.AddError(errors, field, required);
            return null;
        }
        if (text.Length > FinanceLimits.NameMax)
        {
            JsonBody.AddError(errors, field, tooLong);
            return null;
        }
        return text;
    }

    private static (bool Valid, string? Value) ParseLastFour(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (!JsonBody.TryReadText(value, "lastFour", errors, out var text))
        {
            return (false, null);
        }
        if (text is not null && !FourDigits().IsMatch(text))
        {
            JsonBody.AddError(errors, "lastFour", LastFourInvalid);
            return (false, null);
        }
        return (true, text);
    }

    private static string? ParseColor(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (!JsonBody.TryReadText(value, "color", errors, out var text))
        {
            return null;
        }
        if (text is null)
        {
            JsonBody.AddError(errors, "color", ColorRequired);
            return null;
        }
        if (!HexColor().IsMatch(text))
        {
            JsonBody.AddError(errors, "color", ColorInvalid);
            return null;
        }
        return text.ToUpperInvariant();
    }

    private static (bool Valid, decimal? Value) ParseMoney(JsonElement value, string field, Dictionary<string, List<string>> errors)
    {
        decimal amount;
        switch (value.ValueKind)
        {
            case JsonValueKind.Null:
                return (true, null);
            case JsonValueKind.Number when value.TryGetDecimal(out amount):
                break;
            case JsonValueKind.Number:
                JsonBody.AddError(errors, field, Math.Abs(value.GetDouble()) >= (double)FinanceLimits.MaxAmount ? AmountTooLarge : AmountTooManyDecimals);
                return (false, null);
            case JsonValueKind.String when PlainDecimal().IsMatch(value.GetString()!):
                if (!decimal.TryParse(value.GetString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount))
                {
                    JsonBody.AddError(errors, field, AmountTooLarge);
                    return (false, null);
                }
                break;
            default:
                JsonBody.AddError(errors, field, AmountNotNumber);
                return (false, null);
        }

        if (decimal.Round(amount, 2) != amount)
        {
            JsonBody.AddError(errors, field, AmountTooManyDecimals);
            return (false, null);
        }
        if (Math.Abs(amount) > FinanceLimits.MaxAmount)
        {
            JsonBody.AddError(errors, field, AmountTooLarge);
            return (false, null);
        }
        return (true, decimal.Round(amount, 2));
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
            throw new CardValidationException(errors);
        }
    }
}
