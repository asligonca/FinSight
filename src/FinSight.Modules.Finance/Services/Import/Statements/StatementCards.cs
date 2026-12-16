using System.Text.RegularExpressions;

namespace FinSight.Modules.Finance.Services.Import.Statements;

internal static partial class StatementCards
{
    [GeneratedRegex(@"\b\d{4}[ -]?[\d*X]{2}[*X]{2}[ -]?[*X]{4}[ -]?(\d{4})\b|[*X]{4}[ -]?[*X]{4}[ -]?[*X]{4}[ -]?(\d{4})\b", RegexOptions.CultureInvariant)]
    private static partial Regex MaskedCardNumber();

    /// <summary>The last four digits of the first masked card number (5209 32** **** 9550, **** **** **** 9550) in the statement.</summary>
    public static string? FindLastFour(StatementText statement)
    {
        foreach (var line in statement.Lines)
        {
            var match = MaskedCardNumber().Match(line.Text);
            if (match.Success)
            {
                return match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            }
        }
        return null;
    }
}
