namespace FinSight.Modules.Auth.Dtos;

// userId artık token'ın içinde (sub), ayrıca dönmüyoruz
public sealed record LoginResponse(string AccessToken, string TokenType, long ExpiresIn);
