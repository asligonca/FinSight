namespace FinSight.Modules.Auth.Security;

public sealed record AuthUser(long UserId, string Email, string PasswordHash)
{
    public bool IsEnabled => true;

    public bool IsAccountNonLocked => true;

    public bool IsAccountNonExpired => true;

    public bool IsCredentialsNonExpired => true;

    public override string ToString() => $"AuthUser[userId={UserId}, email={Email}, passwordHash=***]";
}
