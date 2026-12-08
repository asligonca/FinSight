using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

// Doğrulama filtresi servise ulaşmadan önce NotBlank alanların null olmadığını garanti eder, bu yüzden bu alanlar null olmayan tip.
// Şifre uzunluğu: [PasswordSize] = Java @Size(15..72) + UTF-8 BAYT sınırı (Java hatası #1: BCrypt 72 bayttan sonrasını yok sayardı)
public sealed record RegisterRequest(
    [property: NotBlank("First name is required")]
    [property: Size("First name must be at most 100 characters", Max = 100)]
    string FirstName,
    [property: Size("Last name must be between 1 and 100 characters", Min = 1, Max = 100)]
    string? LastName,
    [property: NotBlank("Email is required")]
    [property: Email("Email format is invalid")]
    [property: Size("Email must be at most 255 characters", Max = 255)]
    string Email,
    [property: NotBlank("Password is required")]
    [property: PasswordSize]
    [property: PasswordBytes]
    string Password)
{
    public override string ToString()
        => $"RegisterRequest{{firstName='{FirstName}', lastName='{LastName}', email='{Email}', password='[****************]'}}";
}
