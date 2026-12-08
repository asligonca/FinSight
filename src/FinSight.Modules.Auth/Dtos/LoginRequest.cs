using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

public sealed record LoginRequest(
    [property: NotBlank("Email is required")]
    string Email,
    [property: NotBlank("Password is required")]
    string Password)
{
    public override string ToString() => $"LoginRequest[email={Email}, password=***]";
}
