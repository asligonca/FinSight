using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Finance.Services.Import;

/// <summary>
/// Suggests one of the default categories from well-known words in a description ("Migros" → Market,
/// "Netflix" → Eğlence). Rules are tried in order, so "Getir Yemek" is Yeme içme before "Getir" is Market.
/// Words of three letters or fewer must stand alone ("BİM", "ŞOK", "BP"), longer ones may be part of a word.
/// </summary>
internal static class CategoryKeywords
{
    private sealed record Rule(CategoryType Type, string CategoryKey, string[] Words);

    private static readonly Rule[] Rules =
    [
        new(CategoryType.INCOME, "maas", ["maas", "bordro"]),
        new(CategoryType.EXPENSE, "kira", ["kira", "aidat"]),
        new(CategoryType.EXPENSE, "yemeicme", [
            "getiryemek", "yemeksepeti", "ubereats", "trendyolyemek", "restoran", "restaurant", "lokanta", "cafe", "kafe",
            "kahve", "coffee", "starbucks", "espresso", "simit", "pizza", "burger", "doner", "kebap", "pastane", "firin",
            "yemek", "dominos", "mcdonald", "kfc", "popeyes",
        ]),
        new(CategoryType.EXPENSE, "market", [
            "migros", "a101", "bim", "sok", "carrefour", "macrocenter", "getir", "market", "bakkal", "hakmar", "manav",
            "kasap", "istegelsin", "tarimkredi",
        ]),
        new(CategoryType.EXPENSE, "faturalar", [
            "fatura", "elektrik", "enerjisa", "iski", "aski", "izsu", "igdas", "dogalgaz", "turkcell", "vodafone",
            "turktelekom", "superonline", "turknet", "internet",
        ]),
        new(CategoryType.EXPENSE, "ulasim", [
            "shell", "opet", "bp", "totalenergies", "petrolofisi", "akaryakit", "benzin", "istanbulkart", "ankarakart",
            "otopark", "taksi", "bitaksi", "uber", "marti", "pegasus", "thy", "turkhavayollari", "otobus", "hgs", "ogs",
        ]),
        new(CategoryType.EXPENSE, "saglik", ["eczane", "hastane", "medikal", "optik", "klinik", "doktor", "saglik", "laboratuvar"]),
        new(CategoryType.EXPENSE, "eglence", [
            "netflix", "spotify", "youtube", "disney", "blutv", "exxen", "primevideo", "steam", "playstation", "sinema",
            "cinemaximum", "tiyatro", "konser", "biletix", "passo",
        ]),
        new(CategoryType.EXPENSE, "giyim", ["lcwaikiki", "defacto", "koton", "zara", "mango", "boyner", "giyim", "ayakkabi", "mavi", "flo", "hm"]),
    ];

    private const string OtherCategoryKey = "diger";

    /// <summary>The category whose keywords appear in the description, among the given categories of that type.</summary>
    public static long? Match(string? description, CategoryType type, IReadOnlyList<(long Id, string Name)> categoriesOfType)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }
        var key = ImportValues.Key(description);
        var words = Words(description);
        foreach (var rule in Rules.Where(r => r.Type == type))
        {
            if (!rule.Words.Any(w => w.Length > 3 ? key.Contains(w, StringComparison.Ordinal) : words.Contains(w)))
            {
                continue;
            }
            var category = categoriesOfType.FirstOrDefault(c => ImportValues.Key(c.Name) == rule.CategoryKey);
            if (category.Name is not null)
            {
                return category.Id;
            }
        }
        return null;
    }

    /// <summary>The "Diğer" category of the type, so no row is left without a suggestion.</summary>
    public static long? Other(IReadOnlyList<(long Id, string Name)> categoriesOfType)
    {
        var other = categoriesOfType.FirstOrDefault(c => ImportValues.Key(c.Name) == OtherCategoryKey);
        return other.Name is null ? null : other.Id;
    }

    private static HashSet<string> Words(string description)
        => TextNormalizer.Lower(description)
            .Split(c => char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c))
            .Select(ImportValues.Key)
            .Where(w => w.Length > 0)
            .ToHashSet(StringComparer.Ordinal);

    private static string[] Split(this string text, Func<char, bool> separator)
    {
        var parts = new List<string>();
        var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || separator(text[i]))
            {
                if (i > start)
                {
                    parts.Add(text[start..i]);
                }
                start = i + 1;
            }
        }
        return [.. parts];
    }
}
