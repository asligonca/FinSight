namespace FinSight.Modules.Auth.Security;

public interface IVerificationTokenGenerator
{
    // Ham token: 32 rastgele bayt -> Base64URL, dolgusuz -> 43 karakter (mailde / cookie'de giden)
    string Generate();

    // Parmak izi: SHA-256 -> küçük harf hex -> 64 karakter (DB'de saklanan ve aranan)
    string Hash(string rawToken);
}
