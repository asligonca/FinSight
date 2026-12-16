using System.Globalization;
using System.Text.RegularExpressions;

namespace FinSight.Modules.Finance.Services.Import.Statements;

internal static partial class StatementAmounts
{
    [GeneratedRegex(@"^\d{1,3}(?:,\d{3})*\.\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CommaThousands();

    [GeneratedRegex(@"^\d{1,3}(?:\.\d{3})*,\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex DotThousands();

    /// <summary>Reads 1,260.55 (Akbank) or 1.260,55 (Garanti) as 1260.55. Signs are left to the caller.</summary>
    public static bool TryParse(string text, out decimal amount)
    {
        amount = 0;
        string invariant;
        if (CommaThousands().IsMatch(text))
        {
            invariant = text.Replace(",", string.Empty, StringComparison.Ordinal);
        }
        else if (DotThousands().IsMatch(text))
        {
            invariant = text.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.');
        }
        else
        {
            return false;
        }
        return decimal.TryParse(invariant, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount);
    }
}
