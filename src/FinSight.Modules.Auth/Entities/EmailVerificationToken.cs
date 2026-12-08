namespace FinSight.Modules.Auth.Entities;

// email_verification_tokens tablosu. Public setter YOK. created_at'i SaveChanges interceptor'ı TimeProvider'dan yazar.
internal sealed class EmailVerificationToken
{
    // EF için (Java: protected no-arg ctor)
    private EmailVerificationToken()
    {
    }

    private EmailVerificationToken(long userId, string email, string tokenHash, DateTimeOffset expiresAt)
    {
        UserId = userId;
        Email = email ?? throw new ArgumentNullException(nameof(email), "email zorunlu");
        TokenHash = tokenHash ?? throw new ArgumentNullException(nameof(tokenHash), "tokenHash zorunlu");
        // timestamptz'e yalnız UTC ofsetli değer yazılabilir
        ExpiresAt = expiresAt.ToUniversalTime();
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public string Email { get; private set; } = null!;

    public string TokenHash { get; private set; } = null!;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    // Yeni token üret: ham token değil, SHA-256 hash'i saklanır
    public static EmailVerificationToken Issue(long userId, string email, string tokenHash, DateTimeOffset expiresAt)
        => new(userId, email, tokenHash, expiresAt);

    public bool IsUsed => UsedAt is not null;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    public bool IsUsable(DateTimeOffset now) => !IsUsed && !IsExpired(now);

    // Ders 13: token, gönderildiği email hâlâ güncel ise geçerli
    public bool IsIssuedFor(string currentEmail) => string.Equals(Email, currentEmail, StringComparison.Ordinal);

    public void MarkUsed(DateTimeOffset now)
    {
        if (IsUsed)
        {
            throw new InvalidOperationException("Token zaten kullanılmış");
        }
        UsedAt = now.ToUniversalTime();
    }

    // Java: id null ise (henüz kaydedilmemiş) yalnız aynı nesne eşittir; hashCode sabit (id atanınca değişmesin)
    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is EmailVerificationToken other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(EmailVerificationToken).GetHashCode();
}
