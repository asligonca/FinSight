using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Services;

public interface IAuthService
{
    Task<RegisterResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    Task<AuthSession> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    Task<AuthSession> IssueSessionAsync(long userId, CancellationToken cancellationToken = default);

    Task<RefreshResult> RefreshAsync(string? rawRefreshToken, CancellationToken cancellationToken = default);

    Task LogoutAsync(string? rawRefreshToken, CancellationToken cancellationToken = default);

    Task LogoutAllAsync(long userId, CancellationToken cancellationToken = default);

    Task ChangePasswordAsync(long userId, ChangePasswordRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AuthProvider>> LinkedProvidersAsync(long userId, CancellationToken cancellationToken = default);

    Task ChangeEmailAsync(long userId, ChangeEmailRequest request, CancellationToken cancellationToken = default);

    Task RequestAccountDeletionAsync(long userId, ConfirmPasswordRequest request, CancellationToken cancellationToken = default);

    Task RestoreAccountAsync(LoginRequest credentials, CancellationToken cancellationToken = default);

    Task RestorePendingAsync(long userId, CancellationToken cancellationToken = default);

    Task RejectIfPendingDeletionAsync(long userId, CancellationToken cancellationToken = default);
}
