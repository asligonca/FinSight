using FinSight.Modules.Auth.Events;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.Auth.Mail;

internal sealed class EmailChangeNoticeListener(IEmailChangeNoticeSender sender, ILogger<EmailChangeNoticeListener> logger)
    : IAfterCommitHandler<EmailChangeNoticeRequested>
{
    public async Task HandleAsync(EmailChangeNoticeRequested domainEvent, CancellationToken cancellationToken)
    {
        try
        {
            await sender.SendAsync(domainEvent.CurrentEmail, domainEvent.NewEmail, cancellationToken);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Email değişikliği uyarısı gönderilemedi, userId={UserId}", domainEvent.UserId);
        }
    }
}
