using FinSight.Modules.Auth.Events;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.Auth.Mail;

internal sealed class VerificationEmailListener(IVerificationEmailSender sender, ILogger<VerificationEmailListener> logger)
    : IAfterCommitHandler<VerificationEmailRequested>
{
    public async Task HandleAsync(VerificationEmailRequested domainEvent, CancellationToken cancellationToken)
    {
        try
        {
            await sender.SendAsync(domainEvent.Email, domainEvent.RawToken, domainEvent.Purpose, cancellationToken);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Doğrulama maili gönderilemedi, userId={UserId}", domainEvent.UserId);
        }
    }
}
