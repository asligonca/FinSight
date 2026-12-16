namespace FinSight.Modules.Finance.Services;

internal static class ShareCalculator
{
    private const int Scale = 10;
    private const int WholePercent = 100 * Scale;

    public static IReadOnlyList<decimal> Percentages(IReadOnlyList<decimal> totals)
    {
        var sum = totals.Sum();
        if (totals.Count == 0 || sum <= 0)
        {
            return totals.Select(_ => 0m).ToList();
        }

        var tenths = new int[totals.Count];
        var remainders = new decimal[totals.Count];
        for (var i = 0; i < totals.Count; i++)
        {
            var exact = totals[i] * WholePercent / sum;
            tenths[i] = (int)decimal.Floor(exact);
            remainders[i] = exact - tenths[i];
        }

        var missing = WholePercent - tenths.Sum();
        foreach (var index in Enumerable.Range(0, totals.Count).OrderByDescending(i => remainders[i]).ThenBy(i => i).Take(missing))
        {
            tenths[index]++;
        }

        return tenths.Select(t => t / (decimal)Scale).ToList();
    }
}
