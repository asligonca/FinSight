using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;

namespace FinSight.Modules.Auth.Services;

internal sealed class EmailVerificationService(
    IEmailVerificationTokenRepository tokenRepository,
    IVerificationTokenGenerator tokenGenerator,
    IUserService userService,
    IDomainEvents events,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    EmailVerificationOptions options) : IEmailVerificationService
{
    private const string ActiveTokenIndex = "uk_email_verification_tokens_user_active";
    private const string UserEmailConstraint = "uk_users_email";

    public Task<string> IssueTokenAsync(long userId, string email, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var now = timeProvider.GetUtcNow();

            await tokenRepository.DeleteUnusedByUserIdAsync(userId, ct);

            var rawToken = tokenGenerator.Generate();
            var tokenHash = tokenGenerator.Hash(rawToken);

            var token = EmailVerificationToken.Issue(
                userId,
                email,
                tokenHash,
                now + options.TokenTtl);

            tokenRepository.Add(token);
            try
            {
                await tokenRepository.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, ActiveTokenIndex))
            {
                throw new VerificationResendTooSoonException(CeilSeconds(options.ResendCooldown));
            }
            return rawToken;
        }, cancellationToken);

    public async Task<EmailVerificationResult> VerifyAsync(string? rawToken, CancellationToken cancellationToken = default)
    {
        if (rawToken is null || TextNormalizer.IsBlank(rawToken))
        {
            return EmailVerificationResult.INVALID;
        }

        try
        {
            return await unitOfWork.ExecuteAsync(ct => VerifyCoreAsync(rawToken, ct), cancellationToken);
        }
        catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, UserEmailConstraint))
        {
            return EmailVerificationResult.INVALID;
        }
        catch (DbUpdateConcurrencyException)
        {
            return EmailVerificationResult.INVALID;
        }
    }

    private async Task<EmailVerificationResult> VerifyCoreAsync(string rawToken, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var tokenHash = tokenGenerator.Hash(rawToken);

        var userId = await tokenRepository.FindUserIdByTokenHashAsync(tokenHash, ct);
        if (userId is null)
        {
            return EmailVerificationResult.INVALID;
        }
        await tokenRepository.LockUserAsync(userId.Value, ct);

        var token = await tokenRepository.FindByTokenHashAsync(tokenHash, ct);
        if (token is null || !token.IsUsable(now))
        {
            return EmailVerificationResult.INVALID;
        }

        var status = await userService.FindEmailStatusAsync(token.UserId, ct);
        if (status is null)
        {
            return EmailVerificationResult.INVALID;
        }

        if (token.IsIssuedFor(status.Email))
        {
            token.MarkUsed(now);
            if (status.Verified)
            {
                return EmailVerificationResult.ALREADY_VERIFIED;
            }
            await userService.MarkEmailVerifiedAsync(token.UserId, ct);
            return EmailVerificationResult.VERIFIED;
        }

        if (status.PendingEmail is not null && token.IsIssuedFor(status.PendingEmail))
        {
            if (!await userService.ConfirmPendingEmailAsync(token.UserId, ct))
            {
                return EmailVerificationResult.INVALID;
            }
            token.MarkUsed(now);
            return EmailVerificationResult.VERIFIED;
        }

        return EmailVerificationResult.INVALID;
    }

    public Task<ResendResult> ResendAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var status = await userService.FindEmailStatusAsync(userId, ct) ?? throw new UserNotFoundException(userId);

            if (status.PendingEmail is not null)
            {
                await SendVerificationAsync(userId, status.PendingEmail, VerificationPurpose.EMAIL_CHANGE, ct);
                return ResendResult.SENT;
            }
            if (status.Verified)
            {
                return ResendResult.ALREADY_VERIFIED;
            }
            await SendVerificationAsync(userId, status.Email, VerificationPurpose.REGISTRATION, ct);
            return ResendResult.SENT;
        }, cancellationToken);

    public Task SendVerificationAsync(long userId, string email, VerificationPurpose purpose, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await tokenRepository.LockUserAsync(userId, ct);

            var now = timeProvider.GetUtcNow();

            var previous = await tokenRepository.FindByUserIdAndUsedAtIsNullAsync(userId, ct);
            if (previous is not null)
            {
                var allowedAt = previous.CreatedAt + options.ResendCooldown;
                if (now < allowedAt)
                {
                    throw new VerificationResendTooSoonException(CeilSeconds(allowedAt - now));
                }
            }

            var rawToken = await IssueTokenAsync(userId, email, ct);
            events.Raise(new VerificationEmailRequested(userId, email, rawToken, purpose));
        }, cancellationToken);

    private static long CeilSeconds(TimeSpan remaining)
        => (remaining + TimeSpan.FromMilliseconds(999)).Ticks / TimeSpan.TicksPerSecond;
}
