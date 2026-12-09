using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinSight.SharedKernel.Validation;

public static class ObjectValidator
{
    private sealed record FieldInfo(string JsonName, PropertyInfo Property, FieldRuleAttribute[] Rules);

    private static readonly ConcurrentDictionary<Type, FieldInfo[]> Cache = new();

    public static Dictionary<string, List<string>> Validate(object? model)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (model is null)
        {
            return errors;
        }

        foreach (var field in Cache.GetOrAdd(model.GetType(), BuildFields))
        {
            var value = field.Property.GetValue(model);
            foreach (var rule in field.Rules)
            {
                if (rule.IsValid(value))
                {
                    continue;
                }
                if (!errors.TryGetValue(field.JsonName, out var messages))
                {
                    messages = [];
                    errors.Add(field.JsonName, messages);
                }
                messages.Add(rule.Message);
            }
        }
        return errors;
    }

    private static FieldInfo[] BuildFields(Type type)
    {
        var ctorParameters = type.GetConstructors()
            .SelectMany(c => c.GetParameters())
            .Where(p => p.Name is not null)
            .ToLookup(p => p.Name!, StringComparer.OrdinalIgnoreCase);

        var fields = new List<FieldInfo>();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.GetMethod is null)
            {
                continue;
            }

            var rules = property.GetCustomAttributes<FieldRuleAttribute>(true).ToList();
            foreach (var parameter in ctorParameters[property.Name])
            {
                foreach (var rule in parameter.GetCustomAttributes<FieldRuleAttribute>(true))
                {
                    if (!rules.Any(r => r.Equals(rule)))
                    {
                        rules.Add(rule);
                    }
                }
            }

            if (rules.Count == 0)
            {
                continue;
            }

            var jsonName = property.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name
                           ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            fields.Add(new FieldInfo(jsonName, property, [.. rules]));
        }
        return [.. fields];
    }
}
