using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using FinSight.Modules.Auth.Dtos;

namespace FinSight.Modules.Auth.Security;

public sealed partial class BCryptPasswordHasher : IPasswordHasher
{
    // Spring BCryptPasswordEncoder varsayılanı (strength 10). Maliyeti değiştirmek mevcut hash'leri bozmaz (maliyet hash'in içinde)
    public const int WorkFactor = 10;

    // Spring BCryptPasswordEncoder.BCRYPT_PATTERN: $2a$ / $2b$ / $2y$ / $2$ + 2 haneli maliyet + 53 karakter
    [GeneratedRegex(@"\A\$2(a|y|b)?\$(\d\d)\$[./0-9A-Za-z]{53}\z", RegexOptions.CultureInvariant)]
    private static partial Regex BCryptHashPattern();

    // Var olmayan kullanıcı için doğrulama yükü: gerçek bir hash ile AYNI maliyet. Rastgele bir şifreden bir kez üretilir
    private readonly string _dummyHash = BCrypt.Net.BCrypt.HashPassword(
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)), BCrypt.Net.BCrypt.GenerateSalt(WorkFactor, 'a'));

    public string Hash(string rawPassword)
    {
        ArgumentNullException.ThrowIfNull(rawPassword);
        // BCrypt ilk 72 baytı kullanır; fazlasını sessizce atmak "şifrenin sonu fark etmiyor" demektir (karar #1). Doğrulama
        // katmanı (PasswordSize) bunu 400 yapar; buradaki kontrol ona ulaşamamış bir çağrıya karşı son savunma
        if (PasswordRules.Utf8ByteCount(rawPassword) > PasswordRules.MaxUtf8Bytes)
        {
            throw new ArgumentException("Password cannot be more than 72 bytes (UTF-8)", nameof(rawPassword));
        }
        return BCrypt.Net.BCrypt.HashPassword(rawPassword, BCrypt.Net.BCrypt.GenerateSalt(WorkFactor, 'a'));
    }

    public bool Verify(string rawPassword, string? hash)
    {
        ArgumentNullException.ThrowIfNull(rawPassword);

        if (hash is null)
        {
            // Sonuç atılır; amaç yalnızca zaman harcamak
            _ = SafeVerify(rawPassword, _dummyHash);
            return false;
        }
        return SafeVerify(rawPassword, hash);
    }

    private static bool SafeVerify(string rawPassword, string hash)
    {
        // 72 bayttan uzun şifre hiçbir yeni hash'le eşleşemez (Hash reddeder); kesip eşleştirmek "son harfler fark etmez" açığı olurdu
        if (PasswordRules.Utf8ByteCount(rawPassword) > PasswordRules.MaxUtf8Bytes)
        {
            return false;
        }
        // Spring: BCrypt'e benzemeyen hash -> false (hata fırlatmaz)
        if (!BCryptHashPattern().IsMatch(hash))
        {
            return false;
        }
        try
        {
            return BCrypt.Net.BCrypt.Verify(rawPassword, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }
}
