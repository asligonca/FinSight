namespace FinSight.Modules.Auth.Dtos;

public sealed record RotatedSession(long UserId, bool EmailVerified, IssuedRefreshToken RefreshToken);
