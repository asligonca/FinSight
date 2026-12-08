using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Auth.Dtos;

// Hassas işlem istekleri kimliği şifre YA DA Google token ile tekrar doğrular: en az biri dolu olmalı.
// Java String.isBlank() semantiği (JavaString): .NET IsNullOrWhiteSpace farklı karakter kümesi sayar
internal static class Reauthentication
{
    public static bool IsProvided(string? currentPassword, string? googleIdToken)
        => (currentPassword is not null && !JavaString.IsBlank(currentPassword))
           || (googleIdToken is not null && !JavaString.IsBlank(googleIdToken));
}
