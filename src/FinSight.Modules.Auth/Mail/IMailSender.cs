using MimeKit;

namespace FinSight.Modules.Auth.Mail;

// Java JavaMailSender karşılığı: hazır MIME mesajını SMTP'ye iletir. Testlerde mock'lanır (gerçek SMTP yok).
internal interface IMailSender
{
    Task SendAsync(MimeMessage message, CancellationToken cancellationToken = default);
}
