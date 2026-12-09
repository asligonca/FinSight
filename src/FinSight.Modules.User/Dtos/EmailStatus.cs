namespace FinSight.Modules.User.Dtos;

public sealed record EmailStatus(string Email, bool Verified, string? PendingEmail = null);
