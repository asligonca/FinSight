using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Mail;
using MimeKit;
using NSubstitute;

namespace FinSight.UnitTests.Auth.Mail;

public class VerificationEmailSenderTests : IAsyncLifetime
{
    private const string To = "ayse@example.com";
    private const string RawToken = "abc-DEF_123";

    private readonly MailFixture _mail = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _mail.DisposeAsync();

    [Fact]
    public async Task Send_validInput_putsVerifyUrlAndTtlInHtmlBody()
    {
        await _mail.VerificationSender().SendAsync(To, RawToken, VerificationPurpose.REGISTRATION);

        var sent = _mail.SingleSent();
        sent.HtmlBody!.Should().Contain("http://localhost:8080/api/auth/verify-email?token=abc-DEF_123");
        sent.HtmlBody!.Should().Contain("<span>24</span> saat");
        sent.Body!.ContentType.MimeType.Should().Contain("text/html");
    }

    [Fact]
    public async Task Send_validInput_setsFromToAndSubject()
    {
        await _mail.VerificationSender().SendAsync(To, RawToken, VerificationPurpose.REGISTRATION);

        var sent = _mail.SingleSent();
        // Görünen ad + adres: gelen kutusunda "FinSight" yazar
        // MimeKit görünen adı her zaman tırnaklar ("FinSight" <...>); alıcıda gösterilen ad aynıdır
        var from = sent.From.Mailboxes.Single();
        from.Name.Should().Be("FinSight");
        from.Address.Should().Be("no-reply@finsight.local");
        from.ToString().Should().Be("\"FinSight\" <no-reply@finsight.local>");
        sent.To.Mailboxes.Single().ToString().Should().Be("ayse@example.com");
        sent.Subject.Should().Be("FinSight: E-posta adresini doğrula");
    }

    [Fact]
    public async Task Send_invalidFromAddress_throwsInvalidOperationExceptionAndDoesNotSend()
    {
        // Geçersiz gönderen adresi (Java AddressException) mesaj kurulurken patlar
        var sender = _mail.VerificationSender(from: "bozuk adres");

        var act = () => sender.SendAsync(To, RawToken, VerificationPurpose.REGISTRATION);

        var thrown = await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Mail oluşturulamadı");
        thrown.Which.InnerException.Should().BeAssignableTo<FormatException>();
        await _mail.Sender.DidNotReceive().SendAsync(Arg.Any<MimeMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Send_emailChangePurpose_usesChangeTemplateAndSubjectWithSameVerifyUrl()
    {
        await _mail.VerificationSender().SendAsync(To, RawToken, VerificationPurpose.EMAIL_CHANGE);

        var sent = _mail.SingleSent();
        sent.Subject.Should().Be("FinSight: Yeni e-posta adresini doğrula");
        sent.HtmlBody!.Should().Contain("Yeni adresimi doğrula");
        sent.HtmlBody!.Should().Contain("http://localhost:8080/api/auth/verify-email?token=abc-DEF_123");
        sent.HtmlBody!.Should().Contain("<span>24</span> saat").And.NotContain("hoş geldin");
    }

    [Fact]
    public async Task Send_registrationPurpose_usesWelcomeTemplate()
    {
        await _mail.VerificationSender().SendAsync(To, RawToken, VerificationPurpose.REGISTRATION);

        _mail.SingleSent().HtmlBody!.Should().Contain("hoş geldin");
    }

    [Fact]
    public async Task Send_ttlWithFraction_truncatesToWholeHoursLikeJavaDurationToHours()
    {
        await _mail.VerificationSender(ttl: TimeSpan.FromMinutes(150)).SendAsync(To, RawToken, VerificationPurpose.REGISTRATION);

        _mail.SingleSent().HtmlBody!.Should().Contain("<span>2</span> saat");
    }

    [Fact]
    public async Task Send_blankFromName_usesBareAddress()
    {
        await _mail.VerificationSender(fromName: "  ").SendAsync(To, RawToken, VerificationPurpose.REGISTRATION);

        _mail.SingleSent().From.Mailboxes.Single().ToString().Should().Be("no-reply@finsight.local");
    }

    [Fact]
    public async Task Send_turkishFromName_isKeptAsUtf8DisplayName()
    {
        await _mail.VerificationSender(fromName: "FinSight Şirketi İğdır").SendAsync(To, RawToken, VerificationPurpose.REGISTRATION);

        var from = _mail.SingleSent().From.Mailboxes.Single();
        from.Name.Should().Be("FinSight Şirketi İğdır");
        from.Address.Should().Be("no-reply@finsight.local");
    }
}
