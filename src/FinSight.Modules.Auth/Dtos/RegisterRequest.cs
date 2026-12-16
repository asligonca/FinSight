using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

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
    [property: PasswordCharacters]
    string Password)
{
    public override string ToString()
        => $"RegisterRequest{{firstName='{FirstName}', lastName='{LastName}', email='{Email}', password='[****************]'}}";
}
