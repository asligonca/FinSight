using FinSight.Modules.Auth.Events;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.Logging;

namespace FinSight.Modules.Auth.Mail;

// Commit sonrası çalışır (Java @TransactionalEventListener AFTER_COMMIT). Transaction yoksa olay zaten işlenmez.
// Telafi: "tekrar gönder" endpoint'i.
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
            // Mail gidemese de asıl işlem (kayıt) başarılıdır. Email ve ham token loglanmaz, sadece userId ve exception.
            logger.LogError(e, "Doğrulama maili gönderilemedi, userId={UserId}", domainEvent.UserId);
        }
    }
}
