using System.Text;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

// Register ve şifre değiştirme AYNI kuralı kullanır. 72: BCrypt bu uzunluktan sonrasını yok sayar
public static class PasswordRules
{
    public const int MinLength = 15;
    public const int MaxLength = 72;
    public const string SizeMessage = "Password must be between 15 and 72 characters";

    // Karakter sayısı geçerli ama UTF-8 bayt sayısı 72'yi aşıyorsa: "15 ile 72 karakter" mesajı yanıltıcı olurdu (Java'da bu durum 500'dü)
    public const string BytesMessage = "Password must be at most 72 bytes";

    // BCrypt'in sınırı KARAKTER değil BAYT (UTF-8): 72 karakterlik "ş" şifresi 144 bayttır ve fazlası sessizce yok sayılırdı
    public const int MaxUtf8Bytes = 72;

    public static int Utf8ByteCount(string password) => Encoding.UTF8.GetByteCount(password);

    // Java @Size(min, max): uzunluk UTF-16 kod birimi sayısıdır
    public static bool IsLengthValid(string password) => password.Length >= MinLength && password.Length <= MaxLength;

    // C# düzeltmesi (karar #1): UTF-8 bayt sınırı. Karakter sayısı zaten geçersizse bu kural sessiz kalır (o durumda yalnız eski mesaj çıkar)
    public static bool IsByteLimitValid(string password) => !IsLengthValid(password) || Utf8ByteCount(password) <= MaxUtf8Bytes;

    public static bool IsValid(string password) => IsLengthValid(password) && IsByteLimitValid(password);
}

// DTO'da [Size(Min = 15, Max = 72)] yerine kullanılır (Java mesajı birebir). null geçerli (NotBlank ayrıca bakar)
public sealed class PasswordSizeAttribute() : FieldRuleAttribute(PasswordRules.SizeMessage)
{
    public override bool IsValid(object? value) => value is not string s || PasswordRules.IsLengthValid(s);
}

// PasswordSize'ın yanına konur: karakter sayısı 15..72 içinde ama UTF-8 bayt sayısı > 72 ise ayrı mesaj verir
public sealed class PasswordBytesAttribute() : FieldRuleAttribute(PasswordRules.BytesMessage)
{
    public override bool IsValid(object? value) => value is not string s || PasswordRules.IsByteLimitValid(s);
}
