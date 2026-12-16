using System.Text.Json;
using System.Text.RegularExpressions;
using FinSight.Modules.Finance.Dtos;
using FinSight.Modules.Finance.Exceptions;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Finance.Controllers;

public sealed partial class CategoryRequestParser
{
    internal const string NameRequired = "Name is required";
    internal const string NameTooLong = "Name must be at most 50 characters";
    internal const string TypeRequired = "Type is required";
    internal const string TypeInvalid = "Type must be INCOME or EXPENSE";
    internal const string ColorRequired = "Color is required";
    internal const string ColorInvalid = "Color must be in #RRGGBB format";
    internal const string IconRequired = "Icon is required";
    internal const string IconInvalid = "Icon is not supported";
    internal const string MustBeBoolean = "Must be true or false";
    internal const string BodyEmpty = "At least one field is required";

    [GeneratedRegex("^#[0-9A-Fa-f]{6}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex HexColor();

    public NewCategory ParseCreate(JsonElement body)
    {
        var errors = NewErrors();
        string? name = null;
        CategoryType? type = null;
        string? color = null;
        string? icon = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (field, value) in JsonBody.Fields(body))
        {
            seen.Add(field);
            switch (field)
            {
                case "name":
                    name = ParseName(value, errors);
                    break;
                case "type":
                    type = ParseType(value, errors);
                    break;
                case "color":
                    color = ParseColor(value, errors);
                    break;
                case "icon":
                    icon = ParseIcon(value, errors);
                    break;
                default:
                    JsonBody.AddError(errors, field, JsonBody.UnknownField);
                    break;
            }
        }

        RequireWhenMissing(seen, "name", NameRequired, errors);
        RequireWhenMissing(seen, "type", TypeRequired, errors);
        RequireWhenMissing(seen, "color", ColorRequired, errors);
        RequireWhenMissing(seen, "icon", IconRequired, errors);
        ThrowIfAny(errors);
        return new NewCategory(name!, type!.Value, color!, icon!);
    }

    public CategoryUpdate ParseUpdate(JsonElement body)
    {
        var errors = NewErrors();
        CategoryUpdate.Change<string>? name = null;
        CategoryUpdate.Change<string>? color = null;
        CategoryUpdate.Change<string>? icon = null;
        var fields = JsonBody.Fields(body);

        if (fields.Count == 0)
        {
            JsonBody.AddError(errors, "body", BodyEmpty);
        }

        foreach (var (field, value) in fields)
        {
            switch (field)
            {
                case "name":
                    name = Wrap(ParseName(value, errors));
                    break;
                case "color":
                    color = Wrap(ParseColor(value, errors));
                    break;
                case "icon":
                    icon = Wrap(ParseIcon(value, errors));
                    break;
                default:
                    JsonBody.AddError(errors, field, JsonBody.UnknownField);
                    break;
            }
        }

        ThrowIfAny(errors);
        return new CategoryUpdate(name, color, icon);
    }

    public CategoryListQuery ParseListQuery(string? type, string? includeArchived)
    {
        var errors = NewErrors();
        CategoryType? parsedType = null;
        var archived = false;

        if (type is not null)
        {
            if (Enum.GetNames<CategoryType>().Contains(type, StringComparer.Ordinal))
            {
                parsedType = Enum.Parse<CategoryType>(type);
            }
            else
            {
                JsonBody.AddError(errors, "type", TypeInvalid);
            }
        }
        if (includeArchived is not null)
        {
            switch (includeArchived)
            {
                case "true":
                    archived = true;
                    break;
                case "false":
                    break;
                default:
                    JsonBody.AddError(errors, "includeArchived", MustBeBoolean);
                    break;
            }
        }

        ThrowIfAny(errors);
        return new CategoryListQuery(parsedType, archived);
    }

    private static CategoryUpdate.Change<string>? Wrap(string? value)
        => value is null ? null : new CategoryUpdate.Change<string>(value);

    private static string? ParseName(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (!JsonBody.TryReadText(value, "name", errors, out var text))
        {
            return null;
        }
        if (text is null)
        {
            JsonBody.AddError(errors, "name", NameRequired);
            return null;
        }
        if (text.Length > FinanceLimits.NameMax)
        {
            JsonBody.AddError(errors, "name", NameTooLong);
            return null;
        }
        return text;
    }

    internal static CategoryType? ParseType(JsonElement value, Dictionary<string, List<string>> errors)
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
        if (!Enum.GetNames<CategoryType>().Contains(text, StringComparer.Ordinal))
        {
            JsonBody.AddError(errors, "type", TypeInvalid);
            return null;
        }
        return Enum.Parse<CategoryType>(text);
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

    private static string? ParseIcon(JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (!JsonBody.TryReadText(value, "icon", errors, out var text))
        {
            return null;
        }
        if (text is null)
        {
            JsonBody.AddError(errors, "icon", IconRequired);
            return null;
        }
        if (!CategoryIcons.All.Contains(text))
        {
            JsonBody.AddError(errors, "icon", IconInvalid);
            return null;
        }
        return text;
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
            throw new CategoryValidationException(errors);
        }
    }
}
