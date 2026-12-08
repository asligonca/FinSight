using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Mail;

namespace FinSight.UnitTests.Auth.Mail;

// Java EmailVerificationController'ın görünüm kısmı: durum kodu + başlık/mesaj eşlemesi
public class VerifyEmailPagesTests : IAsyncLifetime
{
    private readonly MailTemplateRenderer _renderer = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _renderer.DisposeAsync();

    private VerifyEmailPages Pages() => new(_renderer);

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
