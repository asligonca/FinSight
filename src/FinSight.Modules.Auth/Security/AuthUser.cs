namespace FinSight.Modules.Auth.Security;

// Java AuthUser(UserDetails): kimlik doğrulamanın sonucu. Spring'in login bayrakları (enabled, locked...) burada da hep true:
// KARAR 4.5-a: doğrulanmamış kullanıcı da giriş yapabilir (resend-verification Bearer ister); kısıt token'daki email_verified
// claim'iyle uygulanır. Silinmiş hesap kontrolü bayraklarla değil, şifre doğrulandıktan SONRA serviste yapılır (hesabın varlığı sızmasın).
public sealed record AuthUser(long UserId, string Email, string PasswordHash)
{
    public bool IsEnabled => true;

    public bool IsAccountNonLocked => true;

    public bool IsAccountNonExpired => true;

    public bool IsCredentialsNonExpired => true;

    // Hash log'a sızmasın (Ders 34): kayıt türünün otomatik ToString'i tüm alanları basar, bu yüzden elle yazıldı
    public override string ToString() => $"AuthUser[userId={UserId}, email={Email}, passwordHash=***]";
}
