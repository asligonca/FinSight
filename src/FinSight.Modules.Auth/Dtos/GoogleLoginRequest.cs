using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

public sealed record GoogleLoginRequest(
    [property: NotBlank("Google ID token is required")]
    string IdToken)
{
    // Token log'a sızmasın
    public override string ToString() => "GoogleLoginRequest[idToken=***]";
}
