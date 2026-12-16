using System.Text.Json;
using FinSight.SharedKernel.Text;

namespace FinSight.SharedKernel.Validation;

public static class JsonBody
{
    public const string UnknownField = "Field is unknown or cannot be updated here";
    public const string MustBeString = "Must be a string";

    public static IReadOnlyList<(string Name, JsonElement Value)> Fields(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Request body must be a JSON object");
        }

        var fields = new List<(string Name, JsonElement Value)>();
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var property in body.EnumerateObject())
        {
            if (positions.TryGetValue(property.Name, out var position))
            {
                fields[position] = (property.Name, property.Value);
            }
            else
            {
                positions[property.Name] = fields.Count;
                fields.Add((property.Name, property.Value));
            }
        }
        return fields;
    }

    public static bool TryReadText(JsonElement value, string field, IDictionary<string, List<string>> errors, out string? text)
    {
        text = null;
        if (value.ValueKind == JsonValueKind.Null)
        {
            return true;
        }
        if (value.ValueKind != JsonValueKind.String)
        {
            AddError(errors, field, MustBeString);
            return false;
        }
        var trimmed = TextNormalizer.Trim(value.GetString()!);
        text = trimmed.Length == 0 ? null : trimmed;
        return true;
    }

    public static void AddError(IDictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var messages))
        {
            messages = [];
            errors.Add(field, messages);
        }
        messages.Add(message);
    }
}
