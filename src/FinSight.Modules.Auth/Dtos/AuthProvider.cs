namespace FinSight.Modules.Auth.Dtos;

// Java AuthProvider enum'u. Entity değil DTO ad alanında: ProvidersResponse (JSON) ve IAuthService dışarıya bunu açar,
// entity'ler ise `internal` kalmak zorunda. JSON'a ve veritabanına enum ADI olduğu gibi yazılır (LOCAL/GOOGLE/APPLE)
public enum AuthProvider
{
    LOCAL,
    GOOGLE,
    APPLE,
}
