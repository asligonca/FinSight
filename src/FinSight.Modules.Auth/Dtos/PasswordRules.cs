using System.Text;
using FinSight.SharedKernel.Validation;

namespace FinSight.Modules.Auth.Dtos;

public static class PasswordRules
{
    public const int MinLength = 15;
    public const int MaxLength = 72;
    public const string SizeMessage = "Password must be between 15 and 72 characters";

    public const string BytesMessage = "Password must be at most 72 bytes";

    public const int MaxUtf8Bytes = 72;

    public static int Utf8ByteCount(string password) => Encoding.UTF8.GetByteCount(password);

    public static bool IsLengthValid(string password) => password.Length >= MinLength && password.Length <= MaxLength;

    public static bool IsByteLimitValid(string password) => !IsLengthValid(password) || Utf8ByteCount(password) <= MaxUtf8Bytes;

    public static bool IsValid(string password) => IsLengthValid(password) && IsByteLimitValid(password);
}

public sealed class PasswordSizeAttribute() : FieldRuleAttribute(PasswordRules.SizeMessage)
{
    public override bool IsValid(object? value) => value is not string s || PasswordRules.IsLengthValid(s);
}

public sealed class PasswordBytesAttribute() : FieldRuleAttribute(PasswordRules.BytesMessage)
{
    public override bool IsValid(object? value) => value is not string s || PasswordRules.IsByteLimitValid(s);
}
