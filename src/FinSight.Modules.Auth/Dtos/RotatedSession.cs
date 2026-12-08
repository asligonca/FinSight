namespace FinSight.Modules.Auth.Dtos;

// Başarılı rotation: access token üretmek için userId + güncel doğrulanmışlık, cookie için yeni refresh token
public sealed record RotatedSession(long UserId, bool EmailVerified, IssuedRefreshToken RefreshToken);
