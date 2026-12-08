using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Entities;

// user_identities tablosu: bir kullanıcının giriş yöntemleri (LOCAL şifre, GOOGLE vb.). Public setter YOK.
internal sealed class UserIdentity
{
    // EF için
    private UserIdentity()
    {
    }

    private UserIdentity(long userId, AuthProvider provider, string? providerUserId, string? passwordHash)
    {
        UserId = userId;
        Provider = provider;
        ProviderUserId = providerUserId;
        PasswordHash = passwordHash;
    }

    public long Id { get; private set; }

    public long UserId { get; private set; }

    public AuthProvider Provider { get; private set; }

    public string? ProviderUserId { get; private set; }

    public string? PasswordHash { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    // Email + şifre ile kayıt
    public static UserIdentity Local(long userId, string passwordHash)
        => new(userId, AuthProvider.LOCAL, null,
            passwordHash ?? throw new ArgumentNullException(nameof(passwordHash), "LOCAL kimlik için passwordHash zorunlu"));

    // Google, Apple vb. ile giriş
    public static UserIdentity External(long userId, AuthProvider provider, string providerUserId)
    {
        if (provider == AuthProvider.LOCAL)
        {
            throw new ArgumentException("LOCAL kimlik için local() kullanılmalı", nameof(provider));
        }
        if (providerUserId is null)
        {
            throw new ArgumentNullException(nameof(providerUserId), "Harici kimlik için providerUserId zorunlu");
        }
        return new UserIdentity(userId, provider, providerUserId, null);
    }

    public void RecordLogin(DateTimeOffset now) => LastLoginAt = now.ToUniversalTime();

    public void ChangePassword(string newPasswordHash)
    {
        if (Provider != AuthProvider.LOCAL)
        {
            throw new InvalidOperationException("Sadece LOCAL kimliğin şifresi olur");
        }
        PasswordHash = newPasswordHash ?? throw new ArgumentNullException(nameof(newPasswordHash), "newPasswordHash zorunlu");
    }

    public override bool Equals(object? obj)
        => ReferenceEquals(this, obj) || (obj is UserIdentity other && Id != 0 && Id == other.Id);

    public override int GetHashCode() => typeof(UserIdentity).GetHashCode();
}
