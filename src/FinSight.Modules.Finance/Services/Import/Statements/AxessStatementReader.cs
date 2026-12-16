using System.Globalization;
using System.Text.RegularExpressions;

namespace FinSight.Modules.Finance.Services.Import.Statements;

/// <summary>
/// Akbank Axess credit card statement ("Hesap Özetiniz"). Transaction lines look like
/// <c>13/11/2026  OPENAI *CHATGPT SUBSCR ...  1,260.55</c>; a "(-)" after the amount marks money in
/// (a refund or a card payment). Card payments are skipped because they are not spending.
/// </summary>
internal sealed partial class AxessStatementReader : IBankStatementReader
{
    private static readonly string[] SkippedDescriptionKeys = ["odemeniz", "tesekkur", "oncekidonem"];

    [GeneratedRegex(@"^(\d{2}/\d{2}/\d{4})\s*(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex DateStart();

    [GeneratedRegex(@"^([\d.,]+)\s*(\(-\))?$", RegexOptions.CultureInvariant)]
    private static partial Regex AmountCell();

    [GeneratedRegex(@"^\d{4}\s?[\d*]{2}\*{2}\s?\*{4}\s?(\d{4})$|^\*{4} \*{4} \*{4} (\d{4})", RegexOptions.CultureInvariant)]
    private static partial Regex MaskedCardNumber();

    public string BankName => "Akbank Axess";

    public string? CardLastFour(StatementText statement)
    {
        foreach (var cell in statement.Lines.SelectMany(l => l.Cells))
        {
            var match = MaskedCardNumber().Match(cell.Text);
            if (match.Success)
            {
                return match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            }
        }
        return null;
    }

    public bool CanRead(StatementText statement)
        => statement.Lines.Any(l =>
        {
            var key = ImportValues.Key(l.Text);
            return key.Contains("axess", StringComparison.Ordinal) || key.Contains("akbank", StringComparison.Ordinal);
        });

    public IReadOnlyList<StatementRow> Read(StatementText statement)
    {
        var rows = new List<StatementRow>();
        foreach (var line in statement.Lines)
        {
            if (TryRead(line) is { } row)
            {
                rows.Add(row);
            }
        }
        return rows;
    }

    private static StatementRow? TryRead(StatementLine line)
    {
        var first = DateStart().Match(line.Cells[0].Text);
        if (!first.Success
            || !DateOnly.TryParseExact(first.Groups[1].Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return null;
        }

        var description = new List<string>();
        if (first.Groups[2].Value.Length > 0)
        {
            description.Add(first.Groups[2].Value);
        }
        foreach (var cell in line.Cells.Skip(1))
        {
            var amount = AmountCell().Match(cell.Text);
            if (amount.Success && StatementAmounts.TryParse(amount.Groups[1].Value, out var value))
            {
                var text = string.Join(" ", description).Trim();
                var key = ImportValues.Key(text);
                if (SkippedDescriptionKeys.Any(k => key.Contains(k, StringComparison.Ordinal)))
                {
                    return null;
                }
                var moneyIn = amount.Groups[2].Success;
                return new StatementRow(date, moneyIn ? value : -value, text);
            }
            description.Add(cell.Text);
        }
        return null;
    }
}
