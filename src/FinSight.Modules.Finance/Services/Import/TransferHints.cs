using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Finance.Services.Import;

/// <summary>
/// Spots money sent to or received from a person ("Ayşe Yılmaz - Akbank", "EFT ...") so the preview can
/// suggest a transfer category instead of leaving the row empty.
/// </summary>
internal static class TransferHints
{
    private static readonly string[] BankKeys =
    [
        "akbank", "ziraat", "garanti", "isbank", "isbankasi", "yapikredi", "halkbank", "vakifbank", "qnb", "denizbank",
        "enpara", "papara", "ingbank", "kuveytturk", "albaraka", "sekerbank", "odeabank", "fibabanka", "teb",
    ];

    private static readonly string[] TransferWords = ["havale", "eft", "fast", "virman"];

    private static readonly string[] TransferCategoryKeys = ["transfer", "havale", "paratransferi", "havaleeft"];

    private const string OtherCategoryKey = "diger";

    public static bool LooksLikeTransfer(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return false;
        }
        var words = TextNormalizer.Lower(description)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(w => w.Split(['-', '/', '.', ',', '(', ')', '*', ':'], StringSplitOptions.RemoveEmptyEntries))
            .Select(ImportValues.Key)
            .ToList();
        if (words.Any(w => TransferWords.Contains(w, StringComparer.Ordinal)))
        {
            return true;
        }
        var key = ImportValues.Key(description);
        return BankKeys.Any(b => b.Length > 3 ? key.Contains(b, StringComparison.Ordinal) : words.Contains(b, StringComparer.Ordinal));
    }

    /// <summary>A category named like Transfer or Havale, else the "Diğer" category, of the given type.</summary>
    public static long? Category(IEnumerable<(long Id, string Name)> categoriesOfType)
    {
        var byKey = categoriesOfType.Select(c => (c.Id, Key: ImportValues.Key(c.Name))).ToList();
        foreach (var wanted in TransferCategoryKeys)
        {
            if (byKey.FirstOrDefault(c => c.Key == wanted) is { Key: not null } match)
            {
                return match.Id;
            }
        }
        return byKey.FirstOrDefault(c => c.Key == OtherCategoryKey) is { Key: not null } other ? other.Id : null;
    }
}
