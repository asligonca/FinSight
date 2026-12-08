using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Mail;

// Sonuç sayfası: durum kodu + HTML gövdesi
public sealed record VerifyEmailPageResponse(int StatusCode, string Html);

// EmailVerificationController'ın (Java @Controller, HTML döner) kullandığı sayfa üretici.
// Controller her iki yanıtta da PageHeaders'ı ekler ve ContentType ile döner.
public interface IVerifyEmailPages
{
    // Token URL'de taşınır: Referer ile sızmasın, önbelleğe girmesin
    const string ReferrerPolicyHeader = "Referrer-Policy";
    const string ReferrerPolicyValue = "no-referrer";
    const string CacheControlValue = "no-store";

    // Spring görünümü varsayılanı: text/html;charset=UTF-8
    const string ContentType = "text/html;charset=UTF-8";

    // GET: servise HİÇ dokunmaz, token'ı yalnızca forma taşır (200)
    Task<string> RenderPageAsync(string token);

    // POST: servis sonucunu sayfaya çevirir (VERIFIED/ALREADY_VERIFIED 200, INVALID 400)
    Task<VerifyEmailPageResponse> RenderResultAsync(EmailVerificationResult result);
}

// Java verify-email-page.html / verify-email-result.html (Thymeleaf) ile BAYT BAYT aynı çıktı: şablon metni olduğu gibi (girinti,
// satır sonları, void etiketler), yalnız değişkenler Thymeleaf'in th:value/th:text kaçışıyla (escapeHtml4Xml) yerleştirilir.
// Razor bileşeni kullanılmaz: Razor boşlukları ve void etiketleri farklı yazardı.
internal sealed class VerifyEmailPages : IVerifyEmailPages
{
    private const string InvalidMessage =
        "Bu doğrulama bağlantısı geçersiz ya da süresi dolmuş. Yeni bir doğrulama maili isteyebilirsiniz.";

    private const string Head = """
        <!DOCTYPE html>
        <html lang="tr">
        <head>
            <meta charset="UTF-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="referrer" content="no-referrer">
            <title>Email doğrulama</title>
        </head>
        <body style="font-family: Arial, sans-serif; max-width: 480px; margin: 48px auto; padding: 0 16px; color: #222;">

        """;

    public Task<string> RenderPageAsync(string token) => Task.FromResult(PageHtml(token));

    internal static string PageHtml(string token)
        => Head
            + "    <h2>Email adresinizi doğrulayın</h2>\n"
            + "    <p>Doğrulamayı tamamlamak için aşağıdaki düğmeye basın.</p>\n"
            + "    <form method=\"post\" action=\"/api/auth/verify-email\">\n"
            + $"        <input type=\"hidden\" name=\"token\" value=\"{Escape(token)}\">\n"
            + "        <button type=\"submit\"\n"
            + "                style=\"padding: 12px 24px; background: #2563eb; color: #fff; border: 0; border-radius: 6px; font-size: 16px; cursor: pointer;\">\n"
            + "            Email adresimi doğrula\n"
            + "        </button>\n"
            + "    </form>\n"
            + "</body>\n"
            + "</html>\n";

    internal static string ResultHtml(string title, string message)
        => Head
            + $"    <h2>{Escape(title)}</h2>\n"
            + $"    <p>{Escape(message)}</p>\n"
            + "</body>\n"
            + "</html>\n";

    public Task<VerifyEmailPageResponse> RenderResultAsync(EmailVerificationResult result)
    {
        var (status, title, message) = result switch
        {
            EmailVerificationResult.VERIFIED => (200, "Email adresiniz doğrulandı", "Teşekkürler, hesabınız artık doğrulanmış durumda."),
            EmailVerificationResult.ALREADY_VERIFIED => (200, "Email adresiniz zaten doğrulanmış", "Bu hesap daha önce doğrulandı, başka bir işlem gerekmiyor."),
            EmailVerificationResult.INVALID => (400, "Doğrulama başarısız", InvalidMessage),
            _ => throw new ArgumentOutOfRangeException(nameof(result), result, null),
        };

        return Task.FromResult(new VerifyEmailPageResponse(status, ResultHtml(title, message)));
    }

    // Thymeleaf HtmlEscape.escapeHtml4Xml: & < > " ' (apostrof sayısal: &#39;); diğer karakterler olduğu gibi
    internal static string Escape(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length);
        foreach (var c in value)
        {
            builder.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&#39;",
                _ => c.ToString(),
            });
        }
        return builder.ToString();
    }
}
