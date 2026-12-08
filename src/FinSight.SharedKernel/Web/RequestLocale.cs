using Microsoft.Net.Http.Headers;

namespace FinSight.SharedKernel.Web;

// Tomcat/Spring istek yereli (AcceptHeaderLocaleResolver -> request.getLocale()) ve Content-Language biçimi (Locale.toLanguageTag).
// Ölçülen Java davranışı: en yüksek q'lu etiket seçilir (eşitse ilk), "tr-TR" -> "tr-TR", "EN-us" -> "en-US", "*" -> "und",
// başlık yok/ayrıştırılamaz -> sunucu yereli "en-US". Betik etiketleri (zh-Hant-TW) gibi uç durumlar taklit edilmez.
public static class RequestLocale
{
    public const string Default = "en-US";

    public static string FromAcceptLanguage(string? header)
    {
        if (string.IsNullOrWhiteSpace(header) || !StringWithQualityHeaderValue.TryParseList(header.Split(','), out var values) || values.Count == 0)
        {
            return Default;
        }

        var best = values.Select((v, index) => (v, index)).OrderByDescending(x => x.v.Quality ?? 1.0).ThenBy(x => x.index).First().v;
        var tag = best.Value.Value ?? string.Empty;
        if (tag == "*")
        {
            return "und";
        }

        var parts = tag.Split('-', '_');
        if (parts[0].Length is < 2 or > 8 || !parts[0].All(char.IsAsciiLetter))
        {
            return Default;
        }

        var language = parts[0].ToLowerInvariant();
        return parts.Length >= 2 && parts[1].Length == 2 && parts[1].All(char.IsAsciiLetter)
            ? $"{language}-{parts[1].ToUpperInvariant()}"
            : language;
    }
}
