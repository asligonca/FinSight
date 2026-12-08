using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FinSight.SharedKernel.Validation;

// Bean Validation (@Valid) karşılığı. Çıktı: alan -> mesaj listesi.
// Alan adı JSON adıdır (camelCase; [JsonPropertyName] varsa o) — Java'da FieldError.getField() de JSON/record adıdır.
// Sıra: burada alanlar bildirim sırasında, bir alanın mesajları attribute sırasında. JSON'daki alan sırası ise Java HashMap sırasıdır:
// ValidationProblem.CreateFromBeanValidation uygular (Java'da groupingBy HashMap'e toplar; çalışan uygulamadan ölçüldü).
public static class ObjectValidator
{
    private sealed record FieldInfo(string JsonName, PropertyInfo Property, FieldRuleAttribute[] Rules);

    private static readonly ConcurrentDictionary<Type, FieldInfo[]> Cache = new();

    public static Dictionary<string, List<string>> Validate(object? model)
    {
        // Dictionary yalnız Add ile büyüdüğü için ekleme sırasını korur (System.Text.Json de bu sırayla yazar)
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
        // Record'larda [NotBlank] parametre üzerinde yazılabilir: aynı adlı kurucu parametresinin attribute'ları da okunur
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
                    // Derleyici hem parametreye hem özelliğe yazdıysa çiftleme (Attribute.Equals alan değerlerini karşılaştırır)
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
