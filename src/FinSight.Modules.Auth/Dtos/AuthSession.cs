namespace FinSight.Modules.Auth.Dtos;

// Login ve refresh'in sonucu. Access token JSON gövdeye, refresh token httpOnly cookie'ye gider (controller ayırır)
public sealed record AuthSession(string AccessToken, long ExpiresIn, IssuedRefreshToken RefreshToken)
{
    public override string ToString() => $"AuthSession[accessToken=***, expiresIn={ExpiresIn}, refreshToken={RefreshToken}]";
}
