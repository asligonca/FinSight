namespace FinSight.Modules.Auth.Dtos;

public sealed record AuthSession(string AccessToken, long ExpiresIn, IssuedRefreshToken RefreshToken)
{
    public override string ToString() => $"AuthSession[accessToken=***, expiresIn={ExpiresIn}, refreshToken={RefreshToken}]";
}
