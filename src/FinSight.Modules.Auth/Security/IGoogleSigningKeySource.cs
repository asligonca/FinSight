using Microsoft.IdentityModel.Tokens;

namespace FinSight.Modules.Auth.Security;

public interface IGoogleSigningKeySource
{
    Task<IReadOnlyList<SecurityKey>> GetSigningKeysAsync(string? keyId, CancellationToken cancellationToken);
}

public sealed class SigningKeysUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
