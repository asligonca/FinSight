using System.Globalization;
using FinSight.Modules.Analytics.Dtos;
using FinSight.Modules.Analytics.Exceptions;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Analytics.Controllers;

public sealed class AnalyticsRequestParser
{
    internal const string MonthRequired = "Month is required";
    internal const string MonthFormat = "Month must be in YYYY-MM format";
    internal const string MonthsInvalid = "Months must be between 1 and 24";

    public YearMonth ParseHealth(string? month)
    {
        if (string.IsNullOrEmpty(month))
        {
            throw AnalyticsValidationException.For("month", MonthRequired);
        }
        if (!YearMonth.TryParse(month, out var parsed))
        {
            throw AnalyticsValidationException.For("month", MonthFormat);
        }
        return parsed;
    }

    public AnalyticsQuery ParseOverview(string? to, string? months)
    {
        if (string.IsNullOrEmpty(to))
        {
            throw AnalyticsValidationException.For("to", MonthRequired);
        }
        if (!YearMonth.TryParse(to, out var month))
        {
            throw AnalyticsValidationException.For("to", MonthFormat);
        }
        if (months is null)
        {
            return new AnalyticsQuery(month, AnalyticsLimits.DefaultMonths);
        }
        if (!int.TryParse(months, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count is < 1 or > AnalyticsLimits.MaxMonths)
        {
            throw AnalyticsValidationException.For("months", MonthsInvalid);
        }
        return new AnalyticsQuery(month, count);
    }
}
