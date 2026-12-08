using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Mail;

namespace FinSight.UnitTests.Auth.Mail;

// Java EmailVerificationController'ın görünüm kısmı: durum kodu + başlık/mesaj eşlemesi
public class VerifyEmailPagesTests
{
    private static VerifyEmailPages Pages() => new();

    // Java verify-email-page.html'in Thymeleaf çıktısı (çalışan Java uygulamasından alındı): BAYT BAYT aynı olmalı
    private const string JavaPage = "<!DOCTYPE html>\n<html lang=\"tr\">\n<head>\n    <meta charset=\"UTF-8\">\n"
        + "    <meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n    <meta name=\"referrer\" content=\"no-referrer\">\n"
        + "    <title>Email doğrulama</title>\n</head>\n"
        + "<body style=\"font-family: Arial, sans-serif; max-width: 480px; margin: 48px auto; padding: 0 16px; color: #222;\">\n"
        + "    <h2>Email adresinizi doğrulayın</h2>\n    <p>Doğrulamayı tamamlamak için aşağıdaki düğmeye basın.</p>\n"
        + "    <form method=\"post\" action=\"/api/auth/verify-email\">\n"
        + "        <input type=\"hidden\" name=\"token\" value=\"TOKEN\">\n        <button type=\"submit\"\n"
        + "                style=\"padding: 12px 24px; background: #2563eb; color: #fff; border: 0; border-radius: 6px; font-size: 16px; cursor: pointer;\">\n"
        + "            Email adresimi doğrula\n        </button>\n    </form>\n</body>\n</html>\n";

    [Fact]
    public async Task RenderPage_isByteForByteTheJavaThymeleafOutput()
    {
        (await Pages().RenderPageAsync("abc-123")).Should().Be(JavaPage.Replace("TOKEN", "abc-123"));
    }

    [Fact]
    public async Task RenderPage_escapesTokenLikeThymeleaf()
    {
        // Java çıktısı: value="a&#39;&lt;&gt;&amp;&quot;b ç"
        (await Pages().RenderPageAsync("a'<>&\"b ç")).Should().Contain("value=\"a&#39;&lt;&gt;&amp;&quot;b ç\">");
    }

    [Fact]
    public async Task RenderResult_isByteForByteTheJavaThymeleafOutput()
    {
        var page = await Pages().RenderResultAsync(EmailVerificationResult.VERIFIED);

        page.Html.Should().Be(JavaPage[..JavaPage.IndexOf("    <h2>", StringComparison.Ordinal)]
            + "    <h2>Email adresiniz doğrulandı</h2>\n    <p>Teşekkürler, hesabınız artık doğrulanmış durumda.</p>\n</body>\n</html>\n");
    }

    [Fact]
    public async Task RenderPage_showsFormWithTokenAndPostMethod()
    {
        var html = await Pages().RenderPageAsync("abc-123");

        html.Should().Contain("name=\"token\"").And.Contain("value=\"abc-123\"").And.Contain("method=\"post\"");
    }

    [Fact]
    public async Task RenderResult_verified_is200WithSuccessPage()
    {
        var page = await Pages().RenderResultAsync(EmailVerificationResult.VERIFIED);

        page.StatusCode.Should().Be(200);
        page.Html.Should().Contain("<h2>Email adresiniz doğrulandı</h2>");
        page.Html.Should().Contain("<p>Teşekkürler, hesabınız artık doğrulanmış durumda.</p>");
    }

    [Fact]
    public async Task RenderResult_alreadyVerified_is200WithAlreadyVerifiedPage()
    {
        var page = await Pages().RenderResultAsync(EmailVerificationResult.ALREADY_VERIFIED);

        page.StatusCode.Should().Be(200);
        page.Html.Should().Contain("zaten doğrulanmış");
        page.Html.Should().Contain("<p>Bu hesap daha önce doğrulandı, başka bir işlem gerekmiyor.</p>");
    }

    [Fact]
    public async Task RenderResult_invalid_is400WithGenericMessage()
    {
        var page = await Pages().RenderResultAsync(EmailVerificationResult.INVALID);

        page.StatusCode.Should().Be(400);
        page.Html.Should().Contain("<h2>Doğrulama başarısız</h2>");
        page.Html.Should().Contain("<p>Bu doğrulama bağlantısı geçersiz ya da süresi dolmuş. Yeni bir doğrulama maili isteyebilirsiniz.</p>");
    }

    [Fact]
    public async Task RenderResult_unknownValue_throws()
    {
        var act = () => Pages().RenderResultAsync((EmailVerificationResult)99);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SensitivePageHeaderConstants_matchJavaController()
    {
        IVerifyEmailPages.ReferrerPolicyHeader.Should().Be("Referrer-Policy");
        IVerifyEmailPages.ReferrerPolicyValue.Should().Be("no-referrer");
        IVerifyEmailPages.CacheControlValue.Should().Be("no-store");
        IVerifyEmailPages.ContentType.Should().Be("text/html;charset=UTF-8");
    }
}
