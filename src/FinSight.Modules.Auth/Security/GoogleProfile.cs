namespace FinSight.Modules.Auth.Security;

// Doğrulanmış Google ID token'ından alınanlar. Sub: Google'ın o kullanıcı için sabit kimliği (email değişebilir, sub değişmez)
public sealed record GoogleProfile(string Sub, string Email, bool EmailVerified, string FirstName, string? LastName);
