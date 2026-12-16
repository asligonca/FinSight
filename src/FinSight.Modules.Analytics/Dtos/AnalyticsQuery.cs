using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Analytics.Dtos;

public sealed record AnalyticsQuery(YearMonth To, int Months);
