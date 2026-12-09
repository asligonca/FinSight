using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using FinSight.SharedKernel.Text;
using FinSight.SharedKernel.Web;

namespace FinSight.Modules.Auth.Services;

internal sealed class AuthService(
    IUserService userService,
    IUserIdentityRepository identities,
    IPasswordHasher passwordHasher,
    TimeProvider timeProvider,
    IJwtService jwtService,
    IEmailVerificationService emailVerificationService,
    IDomainEvents events,
    AccountDeletionPolicy deletionPolicy,
    IRefreshTokenService refreshTokenService,
    IGoogleIdTokenVerifier googleVerifier,
    IUnitOfWork unitOfWork,
    IRefreshTokenRepository refreshTokenRepository,
    ILogger<AuthService>? logger = null) : IAuthService
{
    private readonly ILogger _audit = logger ?? NullLogger<AuthService>.Instance;

    public async Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var passwordHash = passwordHasher.Hash(request.Password);
        var response = new RegisterResponse(TextNormalizer.Lower(TextNormalizer.Trim(request.Email)));

        try
        {
            await unitOfWork.ExecuteAsync(async ct =>
            {
                if (await userService.ExistsByEmailAsync(request.Email, ct))
                {
                    return;
                }

                var created = await userService.CreateUserAsync(request.FirstName, request.LastName, request.Email, ct);
                identities.Add(UserIdentity.Local(created.Id, passwordHash));

                var rawToken = await emailVerificationService.IssueTokenAsync(created.Id, created.Email, ct);
                events.Raise(new VerificationEmailRequested(created.Id, created.Email, rawToken, VerificationPurpose.REGISTRATION));
            }, cancellationToken);
        }
        catch (EmailAlreadyExistsException) when (!unitOfWork.InTransaction)
        {
        }
        return response;
    }

    public async Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            return await unitOfWork.ExecuteAsync(async ct =>
            {
                var (authUser, identity) = await AuthenticateAsync(request.Email, request.Password, ct);

                await RejectIfPendingDeletionAsync(authUser.UserId, ct);

                identity.RecordLogin(timeProvider.GetUtcNow());

                var session = await IssueSessionAsync(authUser.UserId, ct);
                _audit.LogInformation("Login succeeded: userId={UserId}", authUser.UserId);
                return session;
            }, cancellationToken);
        }
        catch (BadCredentialsException)
        {
            _audit.LogWarning("Login failed: bad credentials");
            throw;
        }
    }

    public Task<AuthSession> IssueSessionAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var status = await userService.FindEmailStatusAsync(userId, ct) ?? throw new UserNotFoundException(userId);

            var refreshToken = await refreshTokenService.StartSessionAsync(userId, ct);
            return new AuthSession(jwtService.GenerateAccessToken(userId, status.Verified), jwtService.AccessTokenTtlSeconds, refreshToken);
        }, cancellationToken);

    public Task<RefreshResult> RefreshAsync(string? rawRefreshToken, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var result = await refreshTokenService.RotateAsync(rawRefreshToken, ct);
            if (result.Session is not { } session)
            {
                return result.Outcome == RefreshOutcome.LostRace ? RefreshResult.LostRace : RefreshResult.Invalid;
            }
            return RefreshResult.Rotated(new AuthSession(
                jwtService.GenerateAccessToken(session.UserId, session.EmailVerified),
                jwtService.AccessTokenTtlSeconds,
                session.RefreshToken));
        }, cancellationToken);

    public Task LogoutAsync(string? rawRefreshToken, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(ct => refreshTokenService.RevokeSessionAsync(rawRefreshToken, ct), cancellationToken);

    public Task LogoutAllAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await refreshTokenService.RevokeAllForUserAsync(userId, ct);
            _audit.LogInformation("Logout from all devices: userId={UserId}", userId);
        }, cancellationToken);

    public async Task ChangePasswordAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            await ChangePasswordOnceAsync(userId, request, cancellationToken);
        }
        catch (DbUpdateException e) when (!unitOfWork.InTransaction && PostgresErrors.IsUniqueViolation(e, "uk_user_identities_user_provider"))
        {
            await ChangePasswordOnceAsync(userId, request, cancellationToken);
        }
    }

    private Task ChangePasswordOnceAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await ConfirmIdentityAsync(userId, request.CurrentPassword, request.GoogleIdToken, ct);

            var newHash = passwordHasher.Hash(request.NewPassword);
            var identity = await identities.FindByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, ct);
            if (identity is not null)
            {
                identity.ChangePassword(newHash);
            }
            else
            {
                identities.Add(UserIdentity.Local(userId, newHash));
            }
            await refreshTokenService.RevokeAllForUserAsync(userId, ct);
            _audit.LogInformation("Password changed, all sessions revoked: userId={UserId}", userId);
        }, cancellationToken);

    public async Task<IReadOnlyList<AuthProvider>> LinkedProvidersAsync(long userId, CancellationToken cancellationToken = default)
        => [.. (await identities.FindAllByUserIdAsync(userId, cancellationToken)).Select(i => i.Provider)];

    public Task ChangeEmailAsync(long userId, ChangeEmailRequest request, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await ConfirmIdentityAsync(userId, request.CurrentPassword, request.GoogleIdToken, ct);

            var status = await userService.FindEmailStatusAsync(userId, ct) ?? throw new UserNotFoundException(userId);
            if (!status.Verified)
            {
                throw new EmailNotVerifiedException();
            }

            var newEmail = await userService.RequestEmailChangeAsync(userId, request.NewEmail, ct);
            await emailVerificationService.SendVerificationAsync(userId, newEmail, VerificationPurpose.EMAIL_CHANGE, ct);
            events.Raise(new EmailChangeNoticeRequested(userId, status.Email, newEmail));
            _audit.LogInformation("Email change requested: userId={UserId}", userId);
        }, cancellationToken);

    public Task RequestAccountDeletionAsync(long userId, ConfirmPasswordRequest request, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            await ConfirmIdentityAsync(userId, request.CurrentPassword, request.GoogleIdToken, ct);
            await userService.RequestDeletionAsync(userId, timeProvider.GetUtcNow(), ct);
            await refreshTokenService.RevokeAllForUserAsync(userId, ct);
            _audit.LogInformation("Account deletion requested: userId={UserId}", userId);
        }, cancellationToken);

    public Task RestoreAccountAsync(LoginRequest credentials, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var (authUser, _) = await AuthenticateAsync(credentials.Email, credentials.Password, ct);
            await RestorePendingAsync(authUser.UserId, ct);
        }, cancellationToken);

    public Task RestorePendingAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var requestedAt = await userService.FindDeletionRequestedAtAsync(userId, ct);
            if (requestedAt is null)
            {
                return;
            }
            RejectIfPurgeDue(requestedAt.Value);
            await userService.RestoreAsync(userId, ct);
            _audit.LogInformation("Account deletion cancelled (restored): userId={UserId}", userId);
        }, cancellationToken);

    public async Task RejectIfPendingDeletionAsync(long userId, CancellationToken cancellationToken = default)
    {
        var requestedAt = await userService.FindDeletionRequestedAtAsync(userId, cancellationToken);
        if (requestedAt is null)
        {
            return;
        }
        RejectIfPurgeDue(requestedAt.Value);
        throw new AccountPendingDeletionException(deletionPolicy.PurgeAt(requestedAt.Value));
    }

    private async Task<(AuthUser User, UserIdentity Identity)> AuthenticateAsync(string email, string password, CancellationToken ct)
    {
        var raw = password ?? string.Empty;

        var userId = await userService.FindIdByEmailAsync(email, ct);
        if (userId is not null)
        {
            await refreshTokenRepository.LockUserAsync(userId.Value, ct);
        }
        var identity = userId is null ? null : await identities.FindByUserIdAndProviderAsync(userId.Value, AuthProvider.LOCAL, ct);
        if (userId is null || identity is null)
        {
            passwordHasher.Verify(raw, null);
            throw new BadCredentialsException();
        }

        if (!passwordHasher.Verify(raw, identity.PasswordHash))
        {
            throw new BadCredentialsException();
        }
        return (new AuthUser(userId.Value, email, identity.PasswordHash!), identity);
    }

    private void RejectIfPurgeDue(DateTimeOffset requestedAt)
    {
        if (timeProvider.GetUtcNow() >= deletionPolicy.PurgeAt(requestedAt))
        {
            throw new BadCredentialsException();
        }
    }

    private async Task ConfirmIdentityAsync(long userId, string? currentPassword, string? googleIdToken, CancellationToken ct)
    {
        try
        {
            await ConfirmIdentityCoreAsync(userId, currentPassword, googleIdToken, ct);
        }
        catch (InvalidCurrentPasswordException)
        {
            _audit.LogWarning("Re-authentication failed for a sensitive action: userId={UserId}", userId);
            throw;
        }
    }

    private async Task ConfirmIdentityCoreAsync(long userId, string? currentPassword, string? googleIdToken, CancellationToken ct)
    {
        if (googleIdToken is not null && !TextNormalizer.IsBlank(googleIdToken))
        {
            GoogleProfile profile;
            try
            {
                profile = await googleVerifier.VerifyAsync(googleIdToken, ct);
            }
            catch (GoogleTokenInvalidException)
            {
                throw new InvalidCurrentPasswordException();
            }
            var google = await identities.FindByUserIdAndProviderAsync(userId, AuthProvider.GOOGLE, ct);
            var ownGoogleAccount = google is not null && profile.Sub == google.ProviderUserId;
            if (!ownGoogleAccount)
            {
                throw new InvalidCurrentPasswordException();
            }
            return;
        }
        await ConfirmPasswordAsync(userId, currentPassword, ct);
    }

    private async Task ConfirmPasswordAsync(long userId, string? rawPassword, CancellationToken ct)
    {
        var identity = await identities.FindByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, ct) ?? throw new InvalidCurrentPasswordException();
        if (rawPassword is null || !passwordHasher.Verify(rawPassword, identity.PasswordHash))
        {
            throw new InvalidCurrentPasswordException();
        }
    }
}
