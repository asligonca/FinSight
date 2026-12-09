namespace FinSight.Modules.User.Dtos;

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
