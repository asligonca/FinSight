using Microsoft.Extensions.Logging;

namespace FinSight.Api.Startup;

public static class LogFilters
{
    internal static readonly string[] UrlLoggingCategories =
    [
        "Microsoft.AspNetCore.Hosting.Diagnostics",
        "Microsoft.AspNetCore.HttpLogging",
        "System.Net.Http.HttpClient",
    ];

    public static ILoggingBuilder AddFinSightLogFilters(this ILoggingBuilder logging)
    {
        foreach (var category in UrlLoggingCategories)
        {
            logging.AddFilter(category, LogLevel.Warning);
        }
        return logging;
    }
}
