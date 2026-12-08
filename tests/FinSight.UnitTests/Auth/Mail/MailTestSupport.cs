using FinSight.Modules.Auth.Mail;
using FinSight.SharedKernel.Configuration;
using MimeKit;
using NSubstitute;

namespace FinSight.UnitTests.Auth.Mail;

// Gerçek Razor render + gerçek HtmlMailer; yalnızca SMTP kısmı IMailSender mock'u (Java testlerindeki mock JavaMailSender karşılığı)
internal sealed class MailFixture : IAsyncDisposable
{
    public const string From = "no-reply@finsight.local";
    public const string BaseUrl = "http://localhost:8080";

    public IMailSender Sender { get; } = Substitute.For<IMailSender>();

    public MailTemplateRenderer Renderer { get; } = new();

    public List<MimeMessage> Sent { get; } = [];

    public MailFixture()
    {
        Sender.SendAsync(Arg.Do<MimeMessage>(Sent.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
    }

    public HtmlMailer Mailer(string from = From, string fromName = "") =>
        new(Sender, Renderer, new MailOptions { From = from, FromName = fromName });

    public VerificationEmailSender VerificationSender(string from = From, string fromName = "FinSight", TimeSpan? ttl = null) =>
        new(Mailer(from, fromName), new AppOptions { BaseUrl = BaseUrl }, new EmailVerificationOptions { TokenTtl = ttl ?? TimeSpan.FromHours(24) });

    public MimeMessage SingleSent()
    {
        Sent.Should().ContainSingle();
        return Sent[0];
    }

    public ValueTask DisposeAsync() => Renderer.DisposeAsync();
}
