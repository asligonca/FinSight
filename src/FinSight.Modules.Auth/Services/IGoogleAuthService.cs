using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Services;

public interface IGoogleAuthService
{
    Task<AuthSession> LoginAsync(GoogleLoginRequest request, CancellationToken cancellationToken = default);

    Task RestoreAsync(GoogleLoginRequest request, CancellationToken cancellationToken = default);
}
