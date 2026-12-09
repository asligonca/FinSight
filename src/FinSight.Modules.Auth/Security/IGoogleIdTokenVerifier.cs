namespace FinSight.Modules.Auth.Security;

public interface IGoogleIdTokenVerifier
{
    bool IsConfigured { get; }

    Task<GoogleProfile> VerifyAsync(string idToken, CancellationToken cancellationToken = default);
}
