using System.Globalization;
using System.Text.RegularExpressions;

namespace FinSight.Modules.Finance.Services.Import.Statements;

/// <summary>
/// Used when no bank-specific reader recognises the statement, for card statements and account statements alike. A line that starts with a date and has a
/// cell holding only an amount is taken as a transaction; the text between them is the description.
/// Summary lines (totals, minimum payment, balances, card payments) are dropped by keyword. When the table
/// header names Borç / Alacak / Bakiye columns, an amount's column decides its direction and the running
/// balance is ignored. Anything else
/// it gets wrong, the person unticks in the preview.
/// </summary>
internal sealed partial class GenericStatementReader : IBankStatementReader
{
    internal const string Name = "GENERIC";

    private static readonly string[] SummaryKeys =
    [
        "toplam", "asgari", "odemeniz", "tesekkur", "devir", "oncekidonem", "bakiye", "sonodeme", "hesapkesim",
        "donemborcu", "limit", "faizoran", "ekstredonemi", "kesimtarihi",
    ];

    private static readonly string[] CardStatementKeys = ["kredikart", "sonodemetarihi", "asgariodeme", "donemborcu"];

    private static readonly string[] AccountStatementKeys = ["iban", "vadesiz", "hesaphareket", "hesapdokum", "mevduat"];

    private enum Column { Amount, Debit, Credit, Balance }

    private sealed record HeaderColumn(Column Kind, double Center);

    private static readonly string[] Months = ["ocak", "subat", "mart", "nisan", "mayis", "haziran", "temmuz", "agustos", "eylul", "ekim", "kasim", "aralik"];

    [GeneratedRegex(@"^(\d{1,2})[./-](\d{1,2})[./-](\d{4})\b\s*(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex DayFirstDate();

    [GeneratedRegex(@"^(\d{4})-(\d{2})-(\d{2})\b\s*(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"^(\d{1,2})\s+(\p{L}+)\s+(\d{4})\b\s*(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex NamedMonthDate();

    [GeneratedRegex(@"^([+-])?\s*(\d[\d.,]*)\s*(?:TL|TRY|₺)?\s*(\(-\)|\(\+\)|-|\+|A|B)?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex AmountCell();

    public string BankName => Name;

    public bool CanRead(StatementText statement) => true;

    public string? CardLastFour(StatementText statement) => StatementCards.FindLastFour(statement);

    public IReadOnlyList<StatementRow> Read(StatementText statement)
    {
        var allText = ImportValues.Key(string.Join(" ", statement.Lines.Take(200).Select(l => l.Text)));
        var headers = statement.Pages.Select(p => p.Lines.Select(Header).FirstOrDefault(h => h is not null)).ToList();
        var accountStatement = AccountStatementKeys.Any(k => allText.Contains(k, StringComparison.Ordinal))
            || headers.Any(h => h is not null && h.Any(c => c.Kind == Column.Balance));
        var cardStatement = !accountStatement && CardStatementKeys.Any(k => allText.Contains(k, StringComparison.Ordinal));

        var rows = new List<StatementRow>();
        IReadOnlyList<HeaderColumn>? columns = null;
        for (var i = 0; i < statement.Pages.Count; i++)
        {
            columns = headers[i] ?? columns; // a page without a header keeps the previous page's columns
            foreach (var line in statement.Pages[i].Lines)
            {
                if (TryRead(line, cardStatement, columns) is { } row)
                {
                    rows.Add(row);
                }
            }
        }
        return rows;
    }

    /// <summary>A table header line such as "Tarih | Açıklama | Borç | Alacak | Bakiye", or null.</summary>
    private static List<HeaderColumn>? Header(StatementLine line)
    {
        if (TryReadDate(line.Cells[0].Text, out _, out _) || line.Cells.Any(c => AmountCell().IsMatch(c.Text.Trim())))
        {
            return null;
        }
        var columns = new List<HeaderColumn>();
        foreach (var cell in line.Cells)
        {
            var key = ImportValues.Key(cell.Text);
            Column? kind = key.Contains("alacak", StringComparison.Ordinal) ? Column.Credit
                : key.Contains("bakiye", StringComparison.Ordinal) && key.Length <= 12 ? Column.Balance
                : key.Contains("borc", StringComparison.Ordinal) && key.Length <= 14 ? Column.Debit
                : key.StartsWith("tutar", StringComparison.Ordinal) || key.StartsWith("islemtutari", StringComparison.Ordinal) ? Column.Amount
                : null;
            if (kind is { } k)
            {
                columns.Add(new HeaderColumn(k, (cell.Left + cell.Right) / 2));
            }
        }
        return columns.Count >= 2 ? columns : null;
    }

    private static StatementRow? TryRead(StatementLine line, bool cardStatement, IReadOnlyList<HeaderColumn>? columns)
    {
        if (!TryReadDate(line.Cells[0].Text, out var date, out var rest))
        {
            return null;
        }

        var description = new List<string>();
        if (rest.Length > 0)
        {
            description.Add(rest);
        }
        foreach (var cell in line.Cells.Skip(1))
        {
            // A second date (value date) next to the first one is not part of the description.
            if (description.Count == 0 && TryReadDate(cell.Text, out _, out var after) && after.Length == 0)
            {
                continue;
            }
            var amount = AmountCell().Match(cell.Text.Trim());
            if (!amount.Success || !StatementAmounts.TryParse(amount.Groups[2].Value, out var value))
            {
                description.Add(cell.Text);
                continue;
            }

            var column = columns is { Count: > 0 }
                ? columns.MinBy(c => Math.Abs(c.Center - (cell.Left + cell.Right) / 2))!.Kind
                : Column.Amount;
            if (column == Column.Balance)
            {
                continue; // the running balance is not the transaction amount
            }

            var text = string.Join(" ", description).Trim();
            var key = ImportValues.Key(text);
            if (value == 0 || SummaryKeys.Any(k => key.Contains(k, StringComparison.Ordinal)))
            {
                return null;
            }
            var marker = amount.Groups[3].Value.ToUpperInvariant();
            var moneyIn = column switch
            {
                Column.Credit => true,
                Column.Debit => marker is "(-)" or "(+)" or "+" or "A",
                _ => IsMoneyIn(amount.Groups[1].Value, marker, key, cardStatement),
            };
            if (cardStatement && moneyIn && key.Contains("odeme", StringComparison.Ordinal))
            {
                return null; // paying off the card is not income
            }
            return new StatementRow(date, moneyIn ? value : -value, text);
        }
        return null;
    }

    /// <summary>
    /// On a card statement a plain amount is spending and a marked one (minus, "(-)", "+", "A") money back.
    /// On an account statement a minus is spending and a plain amount money in.
    /// </summary>
    private static bool IsMoneyIn(string sign, string marker, string descriptionKey, bool cardStatement)
    {
        if (marker is "(-)" or "(+)" or "+" or "A" || sign == "+" || descriptionKey.Contains("alacak", StringComparison.Ordinal))
        {
            return true;
        }
        if (marker == "B")
        {
            return false;
        }
        var minus = sign == "-" || marker == "-";
        return cardStatement ? minus : !minus;
    }

    private static bool TryReadDate(string text, out DateOnly date, out string rest)
    {
        date = default;
        rest = string.Empty;
        int day, month, year;
        Match match;
        if ((match = DayFirstDate().Match(text)).Success)
        {
            day = Number(match.Groups[1]);
            month = Number(match.Groups[2]);
            year = Number(match.Groups[3]);
        }
        else if ((match = IsoDate().Match(text)).Success)
        {
            year = Number(match.Groups[1]);
            month = Number(match.Groups[2]);
            day = Number(match.Groups[3]);
        }
        else if ((match = NamedMonthDate().Match(text)).Success && Array.IndexOf(Months, ImportValues.Key(match.Groups[2].Value)) is var index and >= 0)
        {
            day = Number(match.Groups[1]);
            month = index + 1;
            year = Number(match.Groups[3]);
        }
        else
        {
            return false;
        }
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(Math.Clamp(year, 1, 9999), month))
        {
            return false;
        }
        date = new DateOnly(year, month, day);
        rest = match.Groups[4].Value.Trim();
        return true;
    }

    private static int Number(Group group) => int.Parse(group.Value, CultureInfo.InvariantCulture);
}
