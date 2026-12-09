using MimeKit;

namespace FinSight.Modules.Auth.Mail;

internal interface IMailSender
{
    Task SendAsync(MimeMessage message, CancellationToken cancellationToken = default);
}
