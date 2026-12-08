using System.Text;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

// Register ve şifre değiştirme AYNI kuralı kullanır. 72: BCrypt bu uzunluktan sonrasını yok sayar
public static class PasswordRules
{
    public const int MinLength = 15;
    public const int MaxLength = 72;
    public const string SizeMessage = "Password must be between 15 and 72 characters";

    // BCrypt'in sınırı KARAKTER değil BAYT (UTF-8): 72 karakterlik "ş" şifresi 144 bayttır ve fazlası sessizce yok sayılırdı
    public const int MaxUtf8Bytes = 72;

    public static int Utf8ByteCount(string password) => Encoding.UTF8.GetByteCount(password);

    // Java @Size(min, max): uzunluk UTF-16 kod birimi sayısıdır. C# düzeltmesi (karar #1): ayrıca UTF-8 bayt sınırı
    public static bool IsValid(string password)
        => password.Length >= MinLength && password.Length <= MaxLength && Utf8ByteCount(password) <= MaxUtf8Bytes;
}

// DTO'da [Size(Min = 15, Max = 72)] yerine kullanılır; aynı mesajı verir, bayt sınırını da uygular. null geçerli (NotBlank ayrıca bakar)
public sealed class PasswordSizeAttribute() : FieldRuleAttribute(PasswordRules.SizeMessage)
{
    public override bool IsValid(object? value) => value is not string s || PasswordRules.IsValid(s);
}
