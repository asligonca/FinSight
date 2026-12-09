using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinSight.Modules.Auth.Services;

internal sealed class GoogleAuthService(
    IGoogleIdTokenVerifier verifier,
    IUserService userService,
    IUserIdentityRepository identityRepository,
    IRefreshTokenService refreshTokenService,
    IAuthService authService,
    TimeProvider timeProvider,
    IUnitOfWork unitOfWork) : IGoogleAuthService
{
    public async Task<AuthSession> LoginAsync(GoogleLoginRequest request, CancellationToken cancellationToken = default)
    {
        var profile = await verifier.VerifyAsync(request.IdToken, cancellationToken);
        try
        {
            return await LoginOnceAsync(profile, cancellationToken);
        }
        catch (Exception e) when (!unitOfWork.InTransaction && IsConcurrentFirstLogin(e))
        {
            return await LoginOnceAsync(profile, cancellationToken);
        }
    }

    private Task<AuthSession> LoginOnceAsync(GoogleProfile profile, CancellationToken cancellationToken)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var userId = await ResolveUserAsync(profile, ct);

            await authService.RejectIfPendingDeletionAsync(userId, ct);
            return await authService.IssueSessionAsync(userId, ct);
        }, cancellationToken);

    private static bool IsConcurrentFirstLogin(Exception e)
        => e is EmailAlreadyExistsException
           || (e is DbUpdateException
               && (PostgresErrors.IsUniqueViolation(e, "uk_user_identities_provider_puid")
                   || PostgresErrors.IsUniqueViolation(e, "uk_user_identities_user_provider")));

    public Task RestoreAsync(GoogleLoginRequest request, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var profile = await verifier.VerifyAsync(request.IdToken, ct);
            var linked = await identityRepository.FindByProviderAndProviderUserIdAsync(AuthProvider.GOOGLE, profile.Sub, ct)
                         ?? throw new GoogleTokenInvalidException();
            await authService.RestorePendingAsync(linked.UserId, ct);
        }, cancellationToken);

    private async Task<long> ResolveUserAsync(GoogleProfile profile, CancellationToken ct)
    {
        var linked = await identityRepository.FindByProviderAndProviderUserIdAsync(AuthProvider.GOOGLE, profile.Sub, ct);
        if (linked is not null)
        {
            linked.RecordLogin(timeProvider.GetUtcNow());
            return linked.UserId;
        }

        if (!profile.EmailVerified)
        {
            throw new GoogleTokenInvalidException();
        }

        var existingId = await userService.FindIdByEmailAsync(profile.Email, ct);
        var userId = existingId is { } id
            ? await ClaimExistingAccountAsync(id, profile, ct)
            : await CreateGoogleUserAsync(profile, ct);

        var identity = UserIdentity.External(userId, AuthProvider.GOOGLE, profile.Sub);
        identity.RecordLogin(timeProvider.GetUtcNow());
        identityRepository.Add(identity);
        return userId;
    }

    private async Task<long> ClaimExistingAccountAsync(long userId, GoogleProfile profile, CancellationToken ct)
    {
        if (await identityRepository.FindByUserIdAndProviderAsync(userId, AuthProvider.GOOGLE, ct) is not null)
        {
            throw new GoogleTokenInvalidException();
        }
        var status = await userService.FindEmailStatusAsync(userId, ct) ?? throw new UserNotFoundException(userId);
        if (!status.Verified)
        {
            await identityRepository.DeleteByUserIdAndProviderAsync(userId, AuthProvider.LOCAL, ct);
            await refreshTokenService.RevokeAllForUserAsync(userId, ct);
            await userService.MarkEmailVerifiedAsync(userId, ct);
            await userService.UpdateProfileAsync(userId, new ProfileUpdate(
                new ProfileUpdate.Change<string?>(profile.FirstName), new ProfileUpdate.Change<string?>(profile.LastName),
                new ProfileUpdate.Change<string?>(null), new ProfileUpdate.Change<DateOnly?>(null)), ct);
            if (await userService.FindDeletionRequestedAtAsync(userId, ct) is not null)
            {
                await userService.RestoreAsync(userId, ct);
            }
        }
        return userId;
    }

    private async Task<long> CreateGoogleUserAsync(GoogleProfile profile, CancellationToken ct)
    {
        var created = await userService.CreateUserAsync(profile.FirstName, profile.LastName, profile.Email, ct);
        await userService.MarkEmailVerifiedAsync(created.Id, ct);
        return created.Id;
    }
}
