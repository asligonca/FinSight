using System.Text.Json.Serialization;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

// Kimlik doğrulama: CurrentPassword YA DA GoogleIdToken (Google ile açılmış, şifresi olmayan hesap için).
// Google-only hesapta bu istek "şifre belirleme" olur
public sealed record ChangePasswordRequest(
    string? CurrentPassword,
    string? GoogleIdToken,
    [property: NotBlank("New password is required")]
    [property: PasswordSize]
    [property: PasswordBytes]
    string NewPassword)
{
    // Java isReauthenticationProvided(): doğrulama hatası alan adı "reauthenticationProvided" (is öneki atılır)
    [JsonIgnore]
    [AssertTrue("Current password or Google ID token is required")]
    public bool ReauthenticationProvided => Reauthentication.IsProvided(CurrentPassword, GoogleIdToken);

    // Şifreler ve token log'a sızmasın
    public override string ToString() => "ChangePasswordRequest[currentPassword=***, googleIdToken=***, newPassword=***]";
}
