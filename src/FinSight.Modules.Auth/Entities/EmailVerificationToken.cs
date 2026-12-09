namespace FinSight.Modules.Auth.Entities;

internal sealed class EmailVerificationToken
{
    private EmailVerificationToken()
    {
    }

    private EmailVerificationToken(long userId, string email, string tokenHash, DateTimeOffset expiresAt)
    {
        UserId = userId;
        Email = email ?? throw new ArgumentNullException(nameof(email), "email zorunlu");
        TokenHash = tokenHash ?? throw new ArgumentNullException(nameof(tokenHash), "tokenHash zorunlu");
        ExpiresAt = expiresAt.ToUniversalTime();
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public string Email { get; private set; } = null!;

    public string TokenHash { get; private set; } = null!;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static EmailVerificationToken Issue(long userId, string email, string tokenHash, DateTimeOffset expiresAt)
        => new(userId, email, tokenHash, expiresAt);

    public bool IsUsed => UsedAt is not null;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool IsUsable(DateTimeOffset now) => !IsUsed && !IsExpired(now);

    public bool IsIssuedFor(string currentEmail) => string.Equals(Email, currentEmail, StringComparison.Ordinal);

    public void MarkUsed(DateTimeOffset now)
    {
        if (IsUsed)
        {
            throw new InvalidOperationException("Token zaten kullanılmış");
        }
        UsedAt = now.ToUniversalTime();
    }

    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is EmailVerificationToken other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(EmailVerificationToken).GetHashCode();
}
