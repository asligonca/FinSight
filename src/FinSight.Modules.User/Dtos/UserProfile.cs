namespace FinSight.Modules.User.Dtos;

// JSON: id, firstName, lastName, email, pendingEmail, phone, birthday (yyyy-MM-dd), emailVerified, createdAt (ISO_INSTANT). Alan SIRASI Java record'uyla aynı
public sealed record UserProfile(
    long Id,
    string FirstName,
    string? LastName,
    string Email,
    string? PendingEmail,
    string? Phone,
    DateOnly? Birthday,
    bool EmailVerified,
    DateTimeOffset CreatedAt);
