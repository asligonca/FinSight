using Microsoft.Extensions.Logging;

namespace FinSight.Api.Startup;

// Doğrulama linki (verify-email?token=...) URL'sinde token taşır. ASP.NET Core "Request starting ... GET http://.../verify-email?token=X"
// satırını Information'da yazar; bu satır log toplayıcılara sızan geçerli bir token olurdu. Java'da (Tomcat access log kapalı,
// Spring sorgu loglamaz) böyle bir satır yok. Filtre appsettings'e değil KODA konur: yapılandırma dosyası/ortam değişkeni
// yanlışlıkla eski seviyeye döndüremesin.
public static class LogFilters
{
    // Tam URL (sorgu dizesi dahil) yazabilen kategoriler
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
