using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Events;

namespace FinSight.Modules.Auth.Services;

public interface IEmailVerificationService
{
    Task<string> IssueTokenAsync(long userId, string email, CancellationToken cancellationToken = default);

    Task<EmailVerificationResult> VerifyAsync(string? rawToken, CancellationToken cancellationToken = default);

    Task<ResendResult> ResendAsync(long userId, CancellationToken cancellationToken = default);

    Task SendVerificationAsync(long userId, string email, VerificationPurpose purpose, CancellationToken cancellationToken = default);
}
