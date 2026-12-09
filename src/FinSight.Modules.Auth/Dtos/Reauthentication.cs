using FinSight.SharedKernel.Text;

namespace FinSight.Modules.Auth.Dtos;

internal static class Reauthentication
{
    public static bool IsProvided(string? currentPassword, string? googleIdToken)
        => (currentPassword is not null && !TextNormalizer.IsBlank(currentPassword))
           || (googleIdToken is not null && !TextNormalizer.IsBlank(googleIdToken));
}
