namespace FinSight.Modules.Auth.Security;

public sealed record GoogleProfile(string Sub, string Email, bool EmailVerified, string FirstName, string? LastName);
