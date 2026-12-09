namespace FinSight.Modules.Auth.Security;

public interface IJwtService
{
    string GenerateAccessToken(long userId, bool emailVerified);

    long AccessTokenTtlSeconds { get; }
}
