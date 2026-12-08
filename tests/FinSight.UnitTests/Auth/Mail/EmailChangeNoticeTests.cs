using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Mail;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FinSight.UnitTests.Auth.Mail;

public class EmailChangeNoticeSenderTests : IAsyncLifetime
{
    private readonly MailFixture _mail = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _mail.DisposeAsync();

    [Fact]
    public async Task Send_goesToCurrentEmailAndShowsOnlyMaskedNewEmail()
    {
        await new EmailChangeNoticeSender(_mail.Mailer()).SendAsync("eski@example.com", "yenihesap@example.org");

        var sent = _mail.SingleSent();
        sent.To.Mailboxes.Single().ToString().Should().Be("eski@example.com");
        sent.Subject.Should().Be("FinSight: E-posta adresin değiştirilmek isteniyor");
        sent.HtmlBody!.Should().Contain("y***@example.org");
        sent.HtmlBody!.Should().NotContain("yenihesap@example.org");
    }

    [Fact]
    public void Mask_keepsFirstCharAndDomainOnly()
    {
        EmailChangeNoticeSender.Mask("ayse.yilmaz@example.com").Should().Be("a***@example.com");
        EmailChangeNoticeSender.Mask("bozuk").Should().Be("***");
    }

    [Fact]
    public void Mask_edgeCases_followJavaRules()
    {
        EmailChangeNoticeSender.Mask("@example.com").Should().Be("***");
        EmailChangeNoticeSender.Mask("").Should().Be("***");
        EmailChangeNoticeSender.Mask("a@b.c").Should().Be("a***@b.c");
        EmailChangeNoticeSender.Mask("ğüş@example.com").Should().Be("ğ***@example.com");
    }

    [Fact]
    public void Mask_firstCharOutsideBmp_isNotSplit()
    {
        // Java charAt(0) vekil çiftin yarısını alırdı (geçersiz metin); C#'ta bütün karakter korunur
        EmailChangeNoticeSender.Mask("\U0001F600x@example.com").Should().Be("\U0001F600***@example.com");
    }
}

public class EmailChangeNoticeListenerTests
{
    private static readonly EmailChangeNoticeRequested Event = new(1L, "eski@example.com", "yeni@example.com");

    private readonly IEmailChangeNoticeSender _sender = Substitute.For<IEmailChangeNoticeSender>();
    private readonly CapturingLogger<EmailChangeNoticeListener> _log = new();

    [Fact]
    public async Task Handle_sendsNoticeToCurrentEmail()
    {
        await new EmailChangeNoticeListener(_sender, _log).HandleAsync(Event, CancellationToken.None);

        await _sender.Received(1).SendAsync("eski@example.com", "yeni@example.com", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_senderFails_doesNotThrow()
    {
        _sender.SendAsync("eski@example.com", "yeni@example.com", Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("smtp down"));

        var act = () => new EmailChangeNoticeListener(_sender, _log).HandleAsync(Event, CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_senderFails_logsOnlyUserId()
    {
        _sender.SendAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new IOException("smtp down")));

        await new EmailChangeNoticeListener(_sender, _log).HandleAsync(Event, CancellationToken.None);

        var entry = _log.Entries.Should().ContainSingle().Which;
        entry.Level.Should().Be(LogLevel.Error);
        entry.Message.Should().Be("Email değişikliği uyarısı gönderilemedi, userId=1");
        entry.Message.Should().NotContain("eski@example.com").And.NotContain("yeni@example.com");
        entry.Exception.Should().BeOfType<IOException>();
    }

    [Fact]
    public void ToString_doesNotExposeEmails()
    {
        Event.ToString().Should().Be("EmailChangeNoticeRequested[userId=1]")
            .And.NotContain("eski@example.com").And.NotContain("yeni@example.com");
    }
}
