using System.Text.Json.Serialization;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

// Kimlik doğrulama: CurrentPassword YA DA GoogleIdToken
public sealed record ChangeEmailRequest(
    string? CurrentPassword,
    string? GoogleIdToken,
    [property: NotBlank("New email is required")]
    [property: Email("Email format is invalid")]
    [property: Size("Email must be at most 255 characters", Max = 255)]
    string NewEmail)
{
    [JsonIgnore]
    [AssertTrue("Current password or Google ID token is required")]
    public bool ReauthenticationProvided => Reauthentication.IsProvided(CurrentPassword, GoogleIdToken);

    public override string ToString() => $"ChangeEmailRequest[currentPassword=***, googleIdToken=***, newEmail={NewEmail}]";
}
