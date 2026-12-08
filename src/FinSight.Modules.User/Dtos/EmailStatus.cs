namespace FinSight.Modules.User.Dtos;

// auth modülü User entity'sini görmez; doğrulama için gereken bilgileri bu DTO ile alır.
// PendingEmail: doğrulanmayı bekleyen yeni adres (email değişikliği), yoksa null
public sealed record EmailStatus(string Email, bool Verified, string? PendingEmail = null);
