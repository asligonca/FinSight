using System.Text.Json.Serialization;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

public sealed record ChangePasswordRequest(
    string? CurrentPassword,
    string? GoogleIdToken,
    [property: NotBlank("New password is required")]
    [property: PasswordSize]
    [property: PasswordBytes]
    [property: PasswordCharacters]
    string NewPassword)
{
    [JsonIgnore]
    [AssertTrue("Current password or Google ID token is required")]
    public bool ReauthenticationProvided => Reauthentication.IsProvided(CurrentPassword, GoogleIdToken);

    public override string ToString() => "ChangePasswordRequest[currentPassword=***, googleIdToken=***, newPassword=***]";
}
