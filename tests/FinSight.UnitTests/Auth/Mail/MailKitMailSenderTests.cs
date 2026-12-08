using System.Text;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Mail;
using FinSight.SharedKernel.Configuration;
using MimeKit;

namespace FinSight.UnitTests.Auth.Mail;

// Gerçek MailKit gönderici + yerel sahte SMTP: başlıklar, UTF-8 ve gönderen biçimi telde doğrulanır
public class MailKitMailSenderTests
{
    private static MailOptions Options(FakeSmtpServer server, bool auth = false) => new()
    {
        Host = "127.0.0.1",
        Port = server.Port,
        From = "no-reply@finsight.local",
        FromName = "FinSight",
        SmtpAuth = auth,
        Username = "kullanici",
        Password = "parola",
    };

    private static MimeMessage ParseReceived(FakeSmtpServer server)
    {
        string raw;
        lock (server.Messages)
        {
            raw = server.Messages.Should().ContainSingle().Which;
        }
        return MimeMessage.Load(new MemoryStream(Encoding.ASCII.GetBytes(raw)));
    }

    [Fact]
    public async Task Send_throughRealMailKit_deliversUtf8SubjectFromToAndHtmlBody()
    {
        await using var server = new FakeSmtpServer();
        await using var mail = new MailFixture();
        var options = Options(server);
        var sender = new VerificationEmailSender(
            new HtmlMailer(new MailKitMailSender(options), mail.Renderer, options),
            new AppOptions { BaseUrl = "http://localhost:8080" },
            new EmailVerificationOptions());

        await sender.SendAsync("ayse@example.com", "abc-DEF_123", VerificationPurpose.REGISTRATION);

        var received = ParseReceived(server);
        received.Subject.Should().Be("FinSight: E-posta adresini doğrula");
        var from = received.From.Mailboxes.Single();
        from.Name.Should().Be("FinSight");
        from.Address.Should().Be("no-reply@finsight.local");
        received.To.Mailboxes.Single().Address.Should().Be("ayse@example.com");
        received.Body!.ContentType.MimeType.Should().Be("text/html");
        received.Body!.ContentType.Charset.Should().Be("utf-8");
        received.HtmlBody!.Should().Contain("http://localhost:8080/api/auth/verify-email?token=abc-DEF_123");
        received.HtmlBody!.Should().Contain("hoş geldin").And.Contain("FinSight’a");
        lock (server.Commands)
        {
            // Zarf adresleri SMTP komutlarında
            server.Commands.Should().Contain(c => c.StartsWith("MAIL FROM:<no-reply@finsight.local>", StringComparison.Ordinal));
            server.Commands.Should().Contain(c => c.StartsWith("RCPT TO:<ayse@example.com>", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Send_turkishDisplayNameAndSubject_areEncodedAsUtf8EncodedWordsOnTheWire()
    {
        await using var server = new FakeSmtpServer();
        var sender = new MailKitMailSender(Options(server));
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(Encoding.UTF8, "Şirket İğdır", "no-reply@finsight.local"));
        message.To.Add(MailboxAddress.Parse("ayse@example.com"));
        message.Subject = "Çalışma güvenliği: ığüşöç";
        message.Body = new TextPart("html") { Text = "<p>Merhaba İstanbul</p>" };

        await sender.SendAsync(message);

        string raw;
        lock (server.Messages)
        {
            raw = server.Messages.Single();
        }
        // Telde yalnız ASCII: başlıklar RFC 2047 UTF-8 kodlu sözcük
        raw.Should().MatchRegex("(?im)^Subject: =\\?utf-8\\?");
        raw.Should().MatchRegex("(?im)^From: =\\?utf-8\\?");
        raw.Any(c => c > 127).Should().BeFalse();

        var parsed = ParseReceived(server);
        parsed.Subject.Should().Be("Çalışma güvenliği: ığüşöç");
        parsed.From.Mailboxes.Single().Name.Should().Be("Şirket İğdır");
        parsed.HtmlBody!.Should().Be("<p>Merhaba İstanbul</p>");
    }

    [Fact]
    public async Task Send_withSmtpAuth_authenticatesWithConfiguredCredentials()
    {
        await using var server = new FakeSmtpServer(advertiseAuth: true);
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse("no-reply@finsight.local"));
        message.To.Add(MailboxAddress.Parse("ayse@example.com"));
        message.Subject = "x";
        message.Body = new TextPart("plain") { Text = "y" };

        await new MailKitMailSender(Options(server, auth: true)).SendAsync(message);

        lock (server.Commands)
        {
            var auth = server.Commands.Should().ContainSingle(c => c.StartsWith("AUTH ", StringComparison.Ordinal)).Which;
            auth.Should().StartWith("AUTH PLAIN ");
            // PLAIN: \0kullanici\0parola
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(auth["AUTH PLAIN ".Length..]));
            decoded.Should().Be("\0kullanici\0parola");
        }
    }

    [Fact]
    public async Task Send_withoutSmtpAuth_doesNotAuthenticate()
    {
        await using var server = new FakeSmtpServer(advertiseAuth: true);
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse("no-reply@finsight.local"));
        message.To.Add(MailboxAddress.Parse("ayse@example.com"));
        message.Subject = "x";
        message.Body = new TextPart("plain") { Text = "y" };

        await new MailKitMailSender(Options(server)).SendAsync(message);

        lock (server.Commands)
        {
            server.Commands.Should().NotContain(c => c.StartsWith("AUTH ", StringComparison.Ordinal));
        }
        lock (server.Messages)
        {
            server.Messages.Should().HaveCount(1);
        }
    }

    [Fact]
    public async Task Send_startTlsRequiredButServerDoesNotOfferIt_failsInsteadOfSendingPlainText()
    {
        await using var server = new FakeSmtpServer();
        var options = new MailOptions { Host = "127.0.0.1", Port = server.Port, SmtpStartTls = true };
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse("no-reply@finsight.local"));
        message.To.Add(MailboxAddress.Parse("ayse@example.com"));
        message.Subject = "x";
        message.Body = new TextPart("plain") { Text = "gizli" };

        var act = () => new MailKitMailSender(options).SendAsync(message);

        await act.Should().ThrowAsync<Exception>();
        lock (server.Messages)
        {
            server.Messages.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Send_serverUnreachable_throws()
    {
        int freePort;
        await using (var probe = new FakeSmtpServer())
        {
            freePort = probe.Port;
        }
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse("no-reply@finsight.local"));
        message.To.Add(MailboxAddress.Parse("ayse@example.com"));
        message.Subject = "x";
        message.Body = new TextPart("plain") { Text = "y" };

        var act = () => new MailKitMailSender(new MailOptions { Host = "127.0.0.1", Port = freePort }).SendAsync(message);

        await act.Should().ThrowAsync<Exception>();
    }
}
