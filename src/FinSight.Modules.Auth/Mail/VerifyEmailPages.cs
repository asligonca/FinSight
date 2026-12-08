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

internal sealed class VerifyEmailPages(IMailTemplateRenderer renderer) : IVerifyEmailPages
{
    private const string InvalidMessage =
        "Bu doğrulama bağlantısı geçersiz ya da süresi dolmuş. Yeni bir doğrulama maili isteyebilirsiniz.";

    public Task<string> RenderPageAsync(string token) =>
        renderer.RenderAsync<VerifyEmailPage>(new Dictionary<string, object?> { ["Token"] = token });

    public async Task<VerifyEmailPageResponse> RenderResultAsync(EmailVerificationResult result)
    {
        var (status, title, message) = result switch
        {
            EmailVerificationResult.VERIFIED => (200, "Email adresiniz doğrulandı", "Teşekkürler, hesabınız artık doğrulanmış durumda."),
            EmailVerificationResult.ALREADY_VERIFIED => (200, "Email adresiniz zaten doğrulanmış", "Bu hesap daha önce doğrulandı, başka bir işlem gerekmiyor."),
            EmailVerificationResult.INVALID => (400, "Doğrulama başarısız", InvalidMessage),
            _ => throw new ArgumentOutOfRangeException(nameof(result), result, null),
        };

        var html = await renderer.RenderAsync<VerifyEmailResultPage>(
            new Dictionary<string, object?> { ["Title"] = title, ["Message"] = message });
        return new VerifyEmailPageResponse(status, html);
    }
}
