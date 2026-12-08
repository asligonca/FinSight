using FinSight.SharedKernel.Configuration;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace FinSight.Modules.Auth.Mail;

// MailKit arkasında SMTP gönderimi (Java spring.mail.* ayarları). Her gönderimde yeni bağlantı: mail seyrek, bağlantı havuzu gereksiz.
internal sealed class MailKitMailSender(MailOptions options) : IMailSender
{
    // JavaMail'de varsayılan zaman aşımı sonsuzdur; tıkanmış SMTP sunucusu isteği sonsuza dek bekletmesin
    private const int TimeoutMilliseconds = 30_000;

    public async Task SendAsync(MimeMessage message, CancellationToken cancellationToken = default)
    {
        using var client = new SmtpClient { Timeout = TimeoutMilliseconds };

        // MAIL_SMTP_STARTTLS=true: sunucu STARTTLS sunmazsa bağlantı kurulmaz (parola/mail açık metin gitmesin); false: şifresiz
        var security = options.SmtpStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
        await client.ConnectAsync(options.Host, options.Port, security, cancellationToken);

        if (options.SmtpAuth)
        {
            await client.AuthenticateAsync(options.Username, options.Password, cancellationToken);
        }

        await client.SendAsync(new SendRequest(message), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
