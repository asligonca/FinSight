using FinSight.Modules.Auth.Events;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.Auth.Mail;

internal sealed class EmailChangeNoticeListener(IEmailChangeNoticeSender sender, ILogger<EmailChangeNoticeListener> logger)
    : IAfterCommitHandler<EmailChangeNoticeRequested>
{
    // Commit sonrası (istek geri alınırsa uyarı da gitmez). Uyarı gidemese de asıl işlem başarılıdır: sadece log
    public async Task HandleAsync(EmailChangeNoticeRequested domainEvent, CancellationToken cancellationToken)
    {
        try
        {
            await sender.SendAsync(domainEvent.CurrentEmail, domainEvent.NewEmail, cancellationToken);
        }
        catch (Exception e)
        {
            // Email adresleri loglanmaz, sadece userId ve exception
            logger.LogError(e, "Email değişikliği uyarısı gönderilemedi, userId={UserId}", domainEvent.UserId);
        }
    }
}
