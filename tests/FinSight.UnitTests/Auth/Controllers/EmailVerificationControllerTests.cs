using System.Net;
using System.Text;
using FinSight.Modules.Auth.Dtos;
using FinSight.UnitTests.Support;
using NSubstitute;
using static FinSight.UnitTests.Auth.Controllers.AuthWebHarness;

namespace FinSight.UnitTests.Auth.Controllers;

// Java EmailVerificationControllerTest: gerçek controller + gerçek Razor sayfaları, servis NSubstitute. Bearer YOK (uçlar herkese açık).
public class EmailVerificationControllerTests
{
    private readonly AuthWebHarness _h = new();

    private static HttpRequestMessage Form(string path, string? body = "token=abc-123", string contentType = "application/x-www-form-urlencoded")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, contentType);
        }
        return request;
    }

    [Fact]
    public async Task GetPage_withoutAuthentication_showsFormAndDoesNotTouchService()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.GetAsync("/api/auth/verify-email?token=abc-123");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("name=\"token\"").And.Contain("value=\"abc-123\"").And.Contain("method=\"post\"");
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        response.Headers.GetValues("Cache-Control").Should().Equal("no-store");
        // GET yan etkisiz: servise (dolayısıyla DB'ye) hiç gidilmez
        _h.EmailVerificationService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task PostVerify_validToken_returns200WithSuccessPage()
    {
        _h.EmailVerificationService.VerifyAsync("abc-123", Arg.Any<CancellationToken>()).Returns(EmailVerificationResult.VERIFIED);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Email adresiniz doğrulandı");
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        await _h.EmailVerificationService.Received(1).VerifyAsync("abc-123", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PostVerify_alreadyVerified_returns200WithAlreadyVerifiedPage()
    {
        _h.EmailVerificationService.VerifyAsync("abc-123", Arg.Any<CancellationToken>()).Returns(EmailVerificationResult.ALREADY_VERIFIED);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("zaten doğrulanmış");
    }

    [Fact]
    public async Task PostVerify_invalidToken_returns400WithGenericMessage()
    {
        _h.EmailVerificationService.VerifyAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(EmailVerificationResult.INVALID);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email", "token=yanlis"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("geçersiz ya da süresi dolmuş");
    }

    [Fact]
    public async Task PostVerify_missingTokenParam_passesEmptyTokenAndReturnsGenericInvalid()
    {
        _h.EmailVerificationService.VerifyAsync("", Arg.Any<CancellationToken>()).Returns(EmailVerificationResult.INVALID);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email", body: ""));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("geçersiz ya da süresi dolmuş");
        await _h.EmailVerificationService.Received(1).VerifyAsync("", Arg.Any<CancellationToken>());
    }

    // ---------- Java'da testi olmayan ayrıntılar (controller satır satır) ----------

    [Fact]
    public async Task GetPage_contentTypeAndHeaders_matchSpringView()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.GetAsync("/api/auth/verify-email?token=abc");

        response.Content.Headers.NonValidated["Content-Type"].ToString().Should().Be("text/html;charset=UTF-8");
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        response.Headers.GetValues("Cache-Control").Should().Equal("no-store");
    }

    [Fact]
    public async Task GetPage_missingTokenParam_rendersFormWithEmptyToken()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.GetAsync("/api/auth/verify-email");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("name=\"token\"").And.Contain("value=\"\"");
        _h.EmailVerificationService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task GetPage_tokenIsHtmlEscaped()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.GetAsync("/api/auth/verify-email?token=" + Uri.EscapeDataString("\"><script>alert(1)</script>"));

        var html = await response.Content.ReadAsStringAsync();
        html.Should().NotContain("<script>alert(1)</script>");
    }

    [Fact]
    public async Task PostVerify_resultPages_haveSensitiveHeadersAndHtmlContentTypeOnEveryStatus()
    {
        _h.EmailVerificationService.VerifyAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(EmailVerificationResult.INVALID);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.NonValidated["Content-Type"].ToString().Should().Be("text/html;charset=UTF-8");
        response.Headers.GetValues("Referrer-Policy").Should().Equal("no-referrer");
        response.Headers.GetValues("Cache-Control").Should().Equal("no-store");
    }

    [Fact]
    public async Task PostVerify_tokenInQueryString_isReadLikeAServletParameter()
    {
        // Spring @RequestParam: sorgu dizgesi + form gövdesi tek parametre kümesi (sorgu önce)
        _h.EmailVerificationService.VerifyAsync("q-token", Arg.Any<CancellationToken>()).Returns(EmailVerificationResult.VERIFIED);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email?token=q-token", body: ""));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await _h.EmailVerificationService.Received(1).VerifyAsync("q-token", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PostVerify_repeatedTokenParameter_isJoinedWithCommaLikeSpring()
    {
        _h.EmailVerificationService.VerifyAsync("a,b", Arg.Any<CancellationToken>()).Returns(EmailVerificationResult.INVALID);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email", "token=a&token=b"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await _h.EmailVerificationService.Received(1).VerifyAsync("a,b", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PostVerify_formEncodedValue_isDecoded()
    {
        _h.EmailVerificationService.VerifyAsync("a b+c/d=", Arg.Any<CancellationToken>()).Returns(EmailVerificationResult.VERIFIED);
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email", "token=a+b%2Bc%2Fd%3D"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("text/plain")]
    public async Task PostVerify_nonFormContentType_returns415AndDoesNotTouchService(string contentType)
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email", "token=abc-123", contentType));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        _h.EmailVerificationService.ReceivedCalls().Should().BeEmpty();
    }

    // Content-Type'ı olduğu gibi (charset eklemeden) gönderen istek: StringContent kurucusu charset eklerdi
    private static HttpRequestMessage RawFormType(string contentType, string body = "token=abc-123")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/verify-email") { Content = new StringContent(body) };
        request.Content.Headers.Remove("Content-Type");
        request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        return request;
    }

    // Java ölçümü: consumes koşulu ham başlığı yazar (charset EKLENMEZ), başlık yoksa 'null'; Accept = form türü
    [Theory]
    [InlineData("application/json", "Content-Type 'application/json' is not supported.")]
    [InlineData("application/xml", "Content-Type 'application/xml' is not supported.")]
    [InlineData("text/plain", "Content-Type 'text/plain' is not supported.")]
    public async Task PostVerify_415_hasSpringDetailAndFormAcceptHeader(string contentType, string detail)
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(RawFormType(contentType));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (await response.Content.ReadAsStringAsync()).Should().Be($"{{\"detail\":\"{detail}\",\"status\":415,\"title\":\"Unsupported Media Type\"}}");
        response.Headers.GetValues("Accept").Should().Equal("application/x-www-form-urlencoded");
    }

    [Fact]
    public async Task PostVerify_withoutContentType_415DetailSaysNull()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email", body: null));

        (await response.Content.ReadAsStringAsync()).Should().Contain("Content-Type 'null' is not supported.");
    }

    [Fact]
    public async Task PostVerify_multipartIsNotFormUrlEncoded_returns415()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(RawFormType("multipart/form-data; boundary=b", "--b\r\nContent-Disposition: form-data; name=\"token\"\r\n\r\nabc\r\n--b--\r\n"));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        _h.EmailVerificationService.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, "en-US")]
    [InlineData("tr-TR,tr;q=0.9", "tr-TR")]
    public async Task GetPage_sendsContentLanguageFromAcceptLanguage(string? acceptLanguage, string expected)
    {
        await using var app = await _h.StartAsync();
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/verify-email");
        if (acceptLanguage is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
        }

        var response = await app.Client.SendAsync(request);

        response.Content.Headers.ContentLanguage.Should().Equal(expected);
    }

    [Fact]
    public async Task GetPage_head_isAnsweredLikeGet()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/api/auth/verify-email"));

        // İzin listesi yalnız GET/POST: HEAD token'sız Java'da 401 (Spring requestMatchers(GET) HEAD'i eşlemez)
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PostVerify_withoutContentType_returns415()
    {
        await using var app = await _h.StartAsync();

        var response = await app.Client.SendAsync(Form("/api/auth/verify-email", body: null));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        _h.EmailVerificationService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task VerifyEmail_otherMethods_areNotPublic_return401WithoutTouchingService()
    {
        await using var app = await _h.StartAsync();

        // PUT izin listesinde yok: Java'da token'sız 401 (yöntem + yol aynen eşleşmeli)
        var response = await app.Client.PutAsync("/api/auth/verify-email", new StringContent(""));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _h.EmailVerificationService.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task VerifyEmail_withInvalidBearer_returns401EvenThoughEndpointIsPublic()
    {
        await using var app = await _h.StartAsync();
        var request = JwtTestSupport.Request(HttpMethod.Get, "/api/auth/verify-email?token=abc", "not-a-real-token");

        var response = await app.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
