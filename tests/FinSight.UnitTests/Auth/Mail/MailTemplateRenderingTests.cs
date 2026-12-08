using FinSight.Modules.Auth.Mail;

namespace FinSight.UnitTests.Auth.Mail;

// Razor çıktısının Java Thymeleaf şablonlarıyla aynı metin/stil/bağlantıyı içerdiğini ve kaçışlamanın çalıştığını kanıtlar
public class MailTemplateRenderingTests : IAsyncLifetime
{
    private const string Font = "font-family: 'Inter', system-ui, -apple-system, 'Segoe UI', Roboto, Arial, sans-serif;";
    private const string Url = "http://localhost:8080/api/auth/verify-email?token=abc-DEF_123";

    private readonly MailTemplateRenderer _renderer = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _renderer.DisposeAsync();

    private Task<string> Render<T>(params (string Name, object? Value)[] parameters)
        where T : Microsoft.AspNetCore.Components.IComponent =>
        _renderer.RenderAsync<T>(parameters.ToDictionary(p => p.Name, p => p.Value));

    // Razor, çerçeve öğelerindeki öznitelik değerlerinde ' karakterini &#x27; yazar ve boş öğeleri "/>" ile kapatır; HTML ayrıştırıcıları
    // için ikisi de Thymeleaf çıktısıyla AYNI anlamdadır. Karşılaştırma için biçim Java şablonlarındaki yazıma çevrilir.
    private static string Norm(string html) => html.Replace("&#x27;", "'").Replace(" />", ">");

    private async Task<string> Verification() => Norm(await Render<VerificationEmail>(("VerifyUrl", Url), ("TtlHours", 24L)));

    private async Task<string> EmailChange() => Norm(await Render<EmailChangeVerification>(("VerifyUrl", Url), ("TtlHours", 24L)));

    private async Task<string> Notice() => Norm(await Render<EmailChangeNotice>(("MaskedNewEmail", "y***@example.org")));

    // ---- Ortak yerleşim (mail-layout.html) ----

    [Theory]
    [InlineData("verification")]
    [InlineData("change")]
    [InlineData("notice")]
    public async Task Layout_everyMail_hasDocumentShellLogoCardAndFooter(string which)
    {
        var html = which switch { "verification" => await Verification(), "change" => await EmailChange(), _ => await Notice() };

        html.Should().StartWith("<!DOCTYPE html>");
        html.Should().Contain("<html lang=\"tr\">");
        html.Should().Contain("<meta charset=\"UTF-8\">");
        html.Should().Contain("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        html.Should().Contain("<meta name=\"color-scheme\" content=\"light\">");
        html.Should().Contain("<meta name=\"supported-color-schemes\" content=\"light\">");
        // Harici CSS/web fontu/script YOK (istemci uyumu + gizlilik)
        html.Should().NotContain("<link").And.NotContain("googleapis").And.NotContain("<script").And.NotContain("@import").And.NotContain("<style");
        html.Should().NotContain("Instrument Sans");
        html.Should().Contain("<body style=\"margin: 0; padding: 0; background: #F5F7FB;\">");
        // Logo: koyu kare içinde beyaz F ve mavi nokta, yanında FinSight
        html.Should().Contain($"style=\"width: 34px; height: 34px; background: #0B0C10; border-radius: 10px; {Font} font-size: 20px; font-weight: 800; line-height: 34px; color: #FFFFFF;\">F<span style=\"color: #2F5BFF;\">.</span></td>");
        html.Should().Contain($"style=\"padding-left: 10px; {Font} font-size: 23px; font-weight: 800; letter-spacing: -0.04em; color: #0B0C10;\">FinSight</td>");
        // Kart ve alt bilgi
        html.Should().Contain($"style=\"background: #FFFFFF; border: 1px solid #E4E9F2; border-radius: 24px; box-shadow: 0 10px 30px rgba(24, 40, 90, 0.08); padding: 36px 32px; {Font} font-size: 16px; line-height: 1.55; color: #0B0C10;\"");
        html.Should().Contain("Bu e-posta FinSight tarafından otomatik olarak gönderildi, lütfen yanıtlama.");
        html.Should().Contain("<table role=\"presentation\" width=\"560\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"width: 100%; max-width: 560px;\">");
        // Thymeleaf'in th: öznitelikleri çıktıda kalmaz
        html.Should().NotContain(" th:").And.NotContain("xmlns:th");
    }

    [Theory]
    [InlineData("verification", "E-posta adresini doğrula", "Hesabını etkinleştirmek için tek bir tıklama yeter.")]
    [InlineData("change", "Yeni e-posta adresini doğrula", "Değişikliği tamamlamak için yeni adresini doğrula.")]
    [InlineData("notice", "E-posta adresin değiştirilmek isteniyor", "Bu işlemi sen yapmadıysan parolanı hemen değiştir.")]
    public async Task Layout_titleAndPreheader_matchJavaFragmentArguments(string which, string title, string preheader)
    {
        var html = which switch { "verification" => await Verification(), "change" => await EmailChange(), _ => await Notice() };

        html.Should().Contain($"<title>{title}</title>");
        html.Should().Contain($"line-height: 1px;\">{preheader}</div>");
        html.Should().Contain("<div style=\"display: none; max-height: 0; overflow: hidden; opacity: 0; color: #F5F7FB; font-size: 1px; line-height: 1px;\">");
    }

    // ---- Ortak parçalar (mail-parts.html) ----

    [Fact]
    public async Task Parts_kickerTitleButtonAndFallback_haveJavaStyles()
    {
        var html = await Verification();

        html.Should().Contain($"<p style=\"margin: 0 0 12px 0; {Font} font-size: 13px; font-weight: 700; letter-spacing: 0.08em; text-transform: uppercase; color: #2F5BFF;\">E-posta doğrulama</p>");
        html.Should().Contain($"<h1 style=\"margin: 0 0 16px 0; {Font} font-size: 28px; font-weight: 700; line-height: 1.15; letter-spacing: -0.035em; color: #0B0C10;\">FinSight’a hoş geldin</h1>");
        html.Should().Contain("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin: 28px 0;\">");
        html.Should().Contain("<td style=\"background: #2F5BFF; border-radius: 999px; box-shadow: 0 8px 20px rgba(47, 91, 255, 0.3);\">");
        html.Should().Contain($"<a href=\"{Url}\" style=\"display: inline-block; padding: 15px 28px; {Font} font-size: 16px; font-weight: 700; color: #FFFFFF; text-decoration: none; border-radius: 999px;\">E-posta adresimi doğrula</a>");
        html.Should().Contain($"<p style=\"margin: 0 0 20px 0; {Font} font-size: 13px; line-height: 1.5; color: #566074;\">");
        html.Should().Contain("Buton çalışmazsa bu adresi tarayıcına yapıştır:<br>");
        html.Should().Contain($"<span style=\"word-break: break-all; font-family: 'SFMono-Regular', Consolas, 'Courier New', monospace; font-size: 12px; color: #0B0C10;\">{Url}</span>");
    }

    // ---- verification-email.html ----

    [Fact]
    public async Task VerificationEmail_hasJavaTexts()
    {
        var html = await Verification();

        html.Should().Contain("<p style=\"margin: 0; color: #0B0C10;\">Hesabını etkinleştirmek için e-posta adresini doğrula. Tek bir tıklama yeter.</p>");
        html.Should().Contain("<p style=\"margin: 0 0 16px 0; font-size: 14px; color: #566074;\">Bu bağlantı <span>24</span> saat geçerli ve yalnızca bir kez kullanılabilir.</p>");
        html.Should().Contain("<p style=\"margin: 0; padding-top: 16px; border-top: 1px solid #E4E9F2; font-size: 13px; color: #566074;\">Bu hesabı sen oluşturmadıysan bu e-postayı yok sayabilirsin.</p>");
        // Aynı bağlantı hem butonda hem düz adres olarak (iki yerde)
        html.Split(Url).Length.Should().Be(3);
    }

    // ---- email-change-verification.html ----

    [Fact]
    public async Task EmailChangeVerification_hasJavaTexts()
    {
        var html = await EmailChange();

        html.Should().Contain(">Yeni e-posta adresi</p>");
        html.Should().Contain(">Yeni e-posta adresini doğrula</h1>");
        html.Should().Contain("<p style=\"margin: 0; color: #0B0C10;\">FinSight hesabının e-posta adresini bu adrese değiştirmek istedin. Değişikliği tamamlamak için adresin sana ait olduğunu doğrula.</p>");
        html.Should().Contain(">Yeni adresimi doğrula</a>");
        html.Should().Contain("<p style=\"margin: 0 0 16px 0; font-size: 14px; color: #566074;\">Doğrulayana kadar giriş adresin <strong style=\"color: #0B0C10;\">değişmez</strong>. Bu bağlantı <span>24</span> saat geçerli ve yalnızca bir kez kullanılabilir.</p>");
        html.Should().Contain("Bu değişikliği sen istemediysen bu e-postayı yok sayabilirsin; hesabında hiçbir şey değişmez.</p>");
        html.Should().NotContain("hoş geldin");
    }

    // ---- email-change-notice.html ----

    [Fact]
    public async Task EmailChangeNotice_hasJavaTextsAndWarningBox()
    {
        var html = await Notice();

        html.Should().Contain(">Güvenlik uyarısı</p>");
        html.Should().Contain(">E-posta adresin değiştirilmek isteniyor</h1>");
        html.Should().Contain("<p style=\"margin: 0 0 16px 0; color: #0B0C10;\">FinSight hesabının e-posta adresinin <strong style=\"color: #0B0C10;\">y***@example.org</strong> olarak değiştirilmesi istendi.</p>");
        html.Should().Contain("<p style=\"margin: 0 0 20px 0; color: #0B0C10;\">Bu işlemi <strong>sen yaptıysan</strong> yeni adrese gönderilen doğrulama bağlantısına tıklaman yeterli. Doğrulanana kadar giriş adresin değişmez.</p>");
        html.Should().Contain("style=\"margin: 0 0 20px 0; background: #FFF6E5; border: 1px solid #F3D9A0; border-radius: 16px;\"");
        html.Should().Contain("style=\"width: 36px; height: 36px; background: #FFEDC7; border-radius: 12px; font-family: Arial, sans-serif; font-size: 20px; font-weight: 700; line-height: 36px; color: #B86E00;\">!</td>");
        html.Should().Contain("<td style=\"padding: 16px 16px 16px 12px; font-size: 15px; line-height: 1.5; color: #0B0C10;\">");
        html.Should().Contain("Bu işlemi <strong>sen yapmadıysan</strong> hesabın risk altında olabilir: hemen parolanı değiştir. Parola değişikliği tüm oturumlarını kapatır.");
        html.Should().Contain(">Bu e-posta güvenliğin için eski adresine gönderildi.</p>");
        // Bildirimde doğrulama düğmesi/bağlantısı yok
        html.Should().NotContain("<a ");
    }

    // ---- Metin değişmezliği: görünür metin (etiketler atılmış) Java şablonlarındaki metinle birebir; yalnız görünüm yeni ----

    private static string VisibleText(string html)
    {
        var body = html[html.IndexOf("<body", StringComparison.Ordinal)..];
        body = System.Text.RegularExpressions.Regex.Replace(body, "<div style=\"display: none.*?</div>", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        body = System.Text.RegularExpressions.Regex.Replace(body, "<[^>]+>", " ");
        return System.Text.RegularExpressions.Regex.Replace(System.Net.WebUtility.HtmlDecode(body), "\\s+", " ").Trim();
    }

    [Fact]
    public async Task VisibleText_verificationEmail_equalsJavaText() =>
        VisibleText(await Verification()).Should().Be(
            "F . FinSight E-posta doğrulama FinSight’a hoş geldin Hesabını etkinleştirmek için e-posta adresini doğrula. Tek bir tıklama yeter. E-posta adresimi doğrula " +
            "Bu bağlantı 24 saat geçerli ve yalnızca bir kez kullanılabilir. Buton çalışmazsa bu adresi tarayıcına yapıştır: " + Url +
            " Bu hesabı sen oluşturmadıysan bu e-postayı yok sayabilirsin. Bu e-posta FinSight tarafından otomatik olarak gönderildi, lütfen yanıtlama.");

    [Fact]
    public async Task VisibleText_emailChangeVerification_equalsJavaText() =>
        VisibleText(await EmailChange()).Should().Be(
            "F . FinSight Yeni e-posta adresi Yeni e-posta adresini doğrula FinSight hesabının e-posta adresini bu adrese değiştirmek istedin. Değişikliği tamamlamak için adresin sana ait olduğunu doğrula. " +
            "Yeni adresimi doğrula Doğrulayana kadar giriş adresin değişmez . Bu bağlantı 24 saat geçerli ve yalnızca bir kez kullanılabilir. Buton çalışmazsa bu adresi tarayıcına yapıştır: " + Url +
            " Bu değişikliği sen istemediysen bu e-postayı yok sayabilirsin; hesabında hiçbir şey değişmez. Bu e-posta FinSight tarafından otomatik olarak gönderildi, lütfen yanıtlama.");

    [Fact]
    public async Task VisibleText_emailChangeNotice_equalsJavaText() =>
        VisibleText(await Notice()).Should().Be(
            "F . FinSight Güvenlik uyarısı E-posta adresin değiştirilmek isteniyor FinSight hesabının e-posta adresinin y***@example.org olarak değiştirilmesi istendi. " +
            "Bu işlemi sen yaptıysan yeni adrese gönderilen doğrulama bağlantısına tıklaman yeterli. Doğrulanana kadar giriş adresin değişmez. " +
            "! Bu işlemi sen yapmadıysan hesabın risk altında olabilir: hemen parolanı değiştir. Parola değişikliği tüm oturumlarını kapatır. " +
            "Bu e-posta güvenliğin için eski adresine gönderildi. Bu e-posta FinSight tarafından otomatik olarak gönderildi, lütfen yanıtlama.");

    // ---- Yeni site paleti (frontend/src/styles.css) ----

    [Theory]
    [InlineData("verification")]
    [InlineData("change")]
    [InlineData("notice")]
    public async Task Design_usesSiteTokensAndNoOldJavaPalette(string which)
    {
        var html = which switch { "verification" => await Verification(), "change" => await EmailChange(), _ => await Notice() };

        // Sitenin değerleri: zemin, mavi, mürekkep, ikincil metin, çizgi
        html.Should().Contain("#F5F7FB").And.Contain("#2F5BFF").And.Contain("#0B0C10").And.Contain("#566074").And.Contain("#E4E9F2");
        html.Should().Contain("font-family: 'Inter', system-ui");
        // Eski Java paleti kalmamalı
        foreach (var old in new[] { "#F5F6F9", "#2D5BFF", "#0A0B0F", "#616778", "#1B1D24", "#E5E8EE", "#3D6BFF", "#FFF4E0", "#B26A00", "Geist Mono" })
        {
            html.Should().NotContain(old);
        }
        // Açık temalı: kart beyaz zemin + koyu yazı; koyu mod için color-scheme light
        html.Should().Contain("background: #FFFFFF;");
    }

    // ---- Türkçe karakter ----

    [Fact]
    public async Task Rendering_turkishCharacters_areNotEntityEncoded()
    {
        var html = Norm(await Render<EmailChangeNotice>(("MaskedNewEmail", "ş***@örnek.com")));

        html.Should().Contain("<strong style=\"color: #0B0C10;\">ş***@örnek.com</strong>");
        html.Should().Contain("değiştirilmek isteniyor").And.Contain("Güvenlik uyarısı");
    }

    [Fact]
    public async Task Rendering_turkishCharactersInTitleAndMessage_areNotEntityEncoded()
    {
        var html = VerifyEmailPages.ResultHtml("ĞÜŞİÖÇ ğüşıöç", "İstanbul’da çalışıyor");

        html.Should().Contain("<h2>ĞÜŞİÖÇ ğüşıöç</h2>").And.Contain("<p>İstanbul’da çalışıyor</p>");
    }

    // ---- XSS kaçışlama (Thymeleaf th:text eşdeğeri) ----

    [Fact]
    public async Task Rendering_scriptInMaskedEmail_isEscaped()
    {
        var html = await Render<EmailChangeNotice>(("MaskedNewEmail", "<script>alert(1)</script>"));

        html.Should().NotContain("<script>");
        html.Should().Contain("&lt;script&gt;alert(1)&lt;/script&gt;");
    }

    [Fact]
    public async Task Rendering_maliciousVerifyUrl_isEscapedInHrefAndText()
    {
        const string evil = "http://x/?a=1&b=\"><script>alert('x')</script>";

        var html = await Render<VerificationEmail>(("VerifyUrl", evil), ("TtlHours", 24L));

        html.Should().NotContain("<script>");
        html.Should().Contain("&amp;b=&quot;&gt;&lt;script&gt;");
        html.Should().Contain("<a href=\"http://x/?a=1&amp;b=&quot;&gt;&lt;script&gt;alert(&#x27;x&#x27;)&lt;/script&gt;\"");
    }

    [Fact]
    public async Task Rendering_scriptInPageToken_isEscapedInHiddenInput()
    {
        var html = VerifyEmailPages.PageHtml("\"><script>alert(1)</script>");

        html.Should().NotContain("<script>");
        html.Should().Contain("value=\"&quot;&gt;&lt;script&gt;alert(1)&lt;/script&gt;\"");
    }

    [Fact]
    public async Task Rendering_scriptInResultTitleAndMessage_isEscaped()
    {
        var html = VerifyEmailPages.ResultHtml("<b>x</b>", "<script>1</script>");

        html.Should().NotContain("<b>").And.NotContain("<script>");
        html.Should().Contain("<h2>&lt;b&gt;x&lt;/b&gt;</h2>").And.Contain("<p>&lt;script&gt;1&lt;/script&gt;</p>");
    }

    // ---- Sayfalar ----

    [Fact]
    public async Task VerifyEmailPage_hasPostFormWithHiddenToken()
    {
        var html = Norm(VerifyEmailPages.PageHtml("abc-123"));

        html.Should().StartWith("<!DOCTYPE html>");
        html.Should().Contain("<html lang=\"tr\">");
        html.Should().Contain("<meta name=\"referrer\" content=\"no-referrer\">");
        html.Should().Contain("<title>Email doğrulama</title>");
        html.Should().Contain("<body style=\"font-family: Arial, sans-serif; max-width: 480px; margin: 48px auto; padding: 0 16px; color: #222;\">");
        html.Should().Contain("<h2>Email adresinizi doğrulayın</h2>");
        html.Should().Contain("<p>Doğrulamayı tamamlamak için aşağıdaki düğmeye basın.</p>");
        html.Should().Contain("<form method=\"post\" action=\"/api/auth/verify-email\">");
        html.Should().Contain("<input type=\"hidden\" name=\"token\" value=\"abc-123\">");
        html.Should().Contain("<button type=\"submit\"");
        html.Should().Contain("style=\"padding: 12px 24px; background: #2563eb; color: #fff; border: 0; border-radius: 6px; font-size: 16px; cursor: pointer;\"");
        html.Should().Contain("Email adresimi doğrula");
    }

    [Fact]
    public async Task VerifyEmailPage_emptyToken_rendersEmptyValue()
    {
        var html = VerifyEmailPages.PageHtml("");

        html.Should().Contain("name=\"token\" value=\"\"");
    }

    [Fact]
    public async Task VerifyEmailResultPage_showsTitleAndMessageWithoutForm()
    {
        var html = VerifyEmailPages.ResultHtml("Sonuç", "Mesaj");

        html.Should().Contain("<meta name=\"referrer\" content=\"no-referrer\">");
        html.Should().Contain("<title>Email doğrulama</title>");
        html.Should().Contain("<h2>Sonuç</h2>").And.Contain("<p>Mesaj</p>");
        html.Should().NotContain("<form");
    }

    [Fact]
    public async Task Rendering_concurrentRenders_doNotInterfere()
    {
        var tasks = Enumerable.Range(0, 30).Select(i =>
            Render<VerificationEmail>(("VerifyUrl", $"http://x/?t=tok-{i}"), ("TtlHours", 24L)));

        var results = await Task.WhenAll(tasks);

        for (var i = 0; i < results.Length; i++)
        {
            results[i].Should().Contain($"tok-{i}");
        }
    }

    // ---- Opus bulgusu 3: HtmlRenderer her render'da yeni ve atılır (tek singleton renderer bileşen durumunu sonsuza dek tutardı) ----

    [Fact]
    public void Renderer_keepsNoLongLivedHtmlRendererField()
    {
        var fields = typeof(MailTemplateRenderer).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

        fields.Select(f => f.FieldType).Should().NotContain(typeof(Microsoft.AspNetCore.Components.Web.HtmlRenderer));
    }

    [Fact]
    public async Task ConcurrentRenders_stayCorrectAndDoNotMixParameters()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 64).Select(i => Task.Run(async () =>
        {
            var url = $"http://localhost:8080/api/auth/verify-email?token=tok{i}-ışğü";
            var html = await Render<VerificationEmail>(("VerifyUrl", url), ("TtlHours", 24L));
            return (i, html);
        })));

        foreach (var (i, html) in results)
        {
            html.Should().StartWith("<!DOCTYPE html>");
            html.Should().Contain($"token=tok{i}-ışğü");
            for (var other = 0; other < 64; other += 7)
            {
                if (other != i)
                {
                    html.Should().NotContain($"token=tok{other}-");
                }
            }
        }
    }
}
