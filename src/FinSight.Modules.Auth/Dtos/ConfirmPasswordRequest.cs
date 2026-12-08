using System.Text.Json.Serialization;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

// Hassas işlemlerde (hesap silme vb.) kimliği tekrar doğrulamak için: çalınmış access token tek başına yetmesin.
// CurrentPassword YA DA GoogleIdToken
public sealed record ConfirmPasswordRequest(string? CurrentPassword, string? GoogleIdToken)
{
    [JsonIgnore]
    [AssertTrue("Current password or Google ID token is required")]
    public bool ReauthenticationProvided => Reauthentication.IsProvided(CurrentPassword, GoogleIdToken);

    public override string ToString() => "ConfirmPasswordRequest[currentPassword=***, googleIdToken=***]";
}
