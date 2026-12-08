using FinSight.SharedKernel.Text;

namespace FinSight.SharedKernel.Validation;

// Jakarta Bean Validation kısıtlarının karşılığı (Java DTO'larında kullanılan dört kısıt: NotBlank, Size, Email, AssertTrue).
// System.ComponentModel.DataAnnotations'tan TÜRETİLMEZ: MVC'nin yerleşik doğrulaması bunları ikinci kez çalıştırıp
// mesajları çiftlemesin diye; doğrulamayı tek yetkili ObjectValidator yapar. Hepsi null'u Java gibi yorumlar.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.Field, AllowMultiple = true)]
public abstract class FieldRuleAttribute(string message) : Attribute
{
    // Java: message = "..." (İngilizce, istemciye gider)
    public string Message { get; } = message;

    public abstract bool IsValid(object? value);
}

// @NotBlank: null veya String.trim() sonrası boş ise geçersiz
public sealed class NotBlankAttribute(string message) : FieldRuleAttribute(message)
{
    public override bool IsValid(object? value) => value is string s && JavaString.Trim(s).Length > 0;
}

// @Size: null geçerli; uzunluk Java String.length() = UTF-16 kod birimi (C# string.Length ile aynı)
public sealed class SizeAttribute(string message) : FieldRuleAttribute(message)
{
    public int Min { get; init; }

    public int Max { get; init; } = int.MaxValue;

    public override bool IsValid(object? value) => value is not string s || (s.Length >= Min && s.Length <= Max);
}

// @Email: null ve "" geçerli (NotBlank ayrıca bakar); Hibernate Validator EmailValidator'ın regex portu
public sealed class EmailAttribute(string message) : FieldRuleAttribute(message)
{
    public override bool IsValid(object? value) => value is not string s || HibernateEmailValidator.IsValid(s);
}

// @AssertTrue: null geçerli, false geçersiz. Java'da getter'a (isXxx) konur; C#'ta bool özelliğe konur
public sealed class AssertTrueAttribute(string message) : FieldRuleAttribute(message)
{
    public override bool IsValid(object? value) => value is not bool b || b;
}
