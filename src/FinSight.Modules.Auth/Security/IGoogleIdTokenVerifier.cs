namespace FinSight.Modules.Auth.Security;

public interface IGoogleIdTokenVerifier
{
    // GOOGLE_CLIENT_ID verilmemişse özellik kapalıdır (uygulama yine açılır)
    bool IsConfigured { get; }

    // Kapalıysa GoogleSignInUnavailableException, token geçersizse GoogleTokenInvalidException
    Task<GoogleProfile> VerifyAsync(string idToken, CancellationToken cancellationToken = default);
}
