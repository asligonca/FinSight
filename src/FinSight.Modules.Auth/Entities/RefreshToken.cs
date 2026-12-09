namespace FinSight.Modules.Auth.Entities;

internal sealed class RefreshToken
{
    private RefreshToken()
    {
    }

    private RefreshToken(long userId, Guid familyId, string tokenHash, DateTimeOffset expiresAt, DateTimeOffset familyExpiresAt)
    {
        UserId = userId;
        FamilyId = familyId;
        TokenHash = tokenHash ?? throw new ArgumentNullException(nameof(tokenHash), "tokenHash zorunlu");
        ExpiresAt = expiresAt.ToUniversalTime();
        FamilyExpiresAt = familyExpiresAt.ToUniversalTime();
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public Guid FamilyId { get; private set; }

    public string TokenHash { get; private set; } = null!;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset FamilyExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static RefreshToken Issue(long userId, Guid familyId, string tokenHash, DateTimeOffset expiresAt, DateTimeOffset familyExpiresAt)
        => new(userId, familyId, tokenHash, expiresAt, familyExpiresAt);

    public bool IsUsed => UsedAt is not null;

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt || now >= FamilyExpiresAt;

    public bool IsActive(DateTimeOffset now) => !IsUsed && !IsRevoked && !IsExpired(now);

    public void MarkUsed(DateTimeOffset now)
    {
        if (IsUsed)
        {
            throw new InvalidOperationException("Refresh token zaten kullanılmış");
        }
        UsedAt = now.ToUniversalTime();
    }

    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is RefreshToken other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(RefreshToken).GetHashCode();
}
