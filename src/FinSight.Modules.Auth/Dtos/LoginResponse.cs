namespace FinSight.Modules.Auth.Dtos;

public sealed record LoginResponse(string AccessToken, string TokenType, long ExpiresIn);
