using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FinSight.Modules.Finance.Dtos;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Finance.Services.Import;

internal static partial class ImportValues
{
    private static readonly string[] DateFormats =
    [
        "d.M.yyyy", "dd.MM.yyyy", "d/M/yyyy", "dd/MM/yyyy", "d-M-yyyy", "dd-MM-yyyy", "yyyy-MM-dd", "yyyy-M-d", "yyyy.MM.dd", "yyyy/MM/dd",
    ];

    [GeneratedRegex(@"^[0-9.,]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex AmountChars();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();

    public static bool TryParseDate(string raw, out DateOnly date)
    {
        var text = raw.Trim();
        var space = text.IndexOfAny([' ', 'T']);
        if (space > 0)
        {
            text = text[..space];
        }
        return DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    public static bool TryParseAmount(string raw, out decimal amount)
    {
        amount = 0;
        var text = raw.Trim()
            .Replace("TRY", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("TL", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("₺", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("\u00A0", string.Empty, StringComparison.Ordinal)
            .Replace("'", string.Empty, StringComparison.Ordinal);

        var negative = false;
        if (text.StartsWith('(') && text.EndsWith(')'))
        {
            negative = true;
            text = text[1..^1];
        }
        if (text.StartsWith('-') || text.StartsWith('−'))
        {
            negative = !negative;
            text = text[1..];
        }
        else if (text.StartsWith('+'))
        {
            text = text[1..];
        }
        if (text.EndsWith('-'))
        {
            negative = !negative;
            text = text[..^1];
        }
        if (text.Length == 0 || !AmountChars().IsMatch(text))
        {
            return false;
        }

        var lastDot = text.LastIndexOf('.');
        var lastComma = text.LastIndexOf(',');
        char? decimalSeparator;
        if (lastDot >= 0 && lastComma >= 0)
        {
            decimalSeparator = lastDot > lastComma ? '.' : ',';
        }
        else if (lastDot < 0 && lastComma < 0)
        {
            decimalSeparator = null;
        }
        else
        {
            var separator = lastDot >= 0 ? '.' : ',';
            var occurrences = text.Count(ch => ch == separator);
            var digitsAfter = text.Length - text.LastIndexOf(separator) - 1;
            decimalSeparator = occurrences == 1 && digitsAfter != 3 ? separator : null;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch == decimalSeparator)
            {
                builder.Append('.');
            }
            else if (char.IsAsciiDigit(ch))
            {
                builder.Append(ch);
            }
        }

        var normalized = builder.ToString();
        if (normalized.Length == 0 || normalized == "." || normalized.Count(ch => ch == '.') > 1)
        {
            return false;
        }
        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount))
        {
            return false;
        }
        if (negative)
        {
            amount = -amount;
        }
        return true;
    }

    public static CategoryType? ParseType(string raw) => Key(raw) switch
    {
        "gelir" or "income" or "in" or "alacak" => CategoryType.INCOME,
        "gider" or "expense" or "out" or "borc" or "harcama" => CategoryType.EXPENSE,
        _ => null,
    };

    public static string Key(string raw)
    {
        var lower = TextNormalizer.Lower(raw.Trim());
        var builder = new StringBuilder(lower.Length);
        foreach (var ch in lower)
        {
            var folded = ch switch
            {
                'ı' => 'i',
                'ç' => 'c',
                'ğ' => 'g',
                'ö' => 'o',
                'ş' => 's',
                'ü' => 'u',
                'â' => 'a',
                'î' => 'i',
                'û' => 'u',
                _ => ch,
            };
            if (char.IsAsciiLetterOrDigit(folded))
            {
                builder.Append(folded);
            }
        }
        return builder.ToString();
    }

    public static string TextKey(string? raw)
        => raw is null ? string.Empty : TextNormalizer.Lower(Whitespace().Replace(TextNormalizer.Trim(raw), " "));

    public static string Fingerprint(DateOnly date, CategoryType type, decimal amount, string? description, int occurrence, long? cardId = null)
    {
        var text = string.Join(
            '|',
            date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            type.ToString(),
            decimal.Round(amount, 2).ToString("0.00", CultureInfo.InvariantCulture),
            TextKey(description),
            occurrence.ToString(CultureInfo.InvariantCulture));
        if (cardId is { } card)
        {
            text += "|card:" + card.ToString(CultureInfo.InvariantCulture);
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public static List<string> Fingerprints(IEnumerable<(DateOnly Date, CategoryType Type, decimal Amount, string? Description)> rows, long? cardId = null)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var row in rows)
        {
            var baseKey = Fingerprint(row.Date, row.Type, row.Amount, row.Description, 0);
            var occurrence = seen.GetValueOrDefault(baseKey) + 1;
            seen[baseKey] = occurrence;
            result.Add(Fingerprint(row.Date, row.Type, row.Amount, row.Description, occurrence, cardId));
        }
        return result;
    }
}
