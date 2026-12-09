using FinSight.SharedKernel.Text;

namespace FinSight.SharedKernel.Validation;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.Field, AllowMultiple = true)]
public abstract class FieldRuleAttribute(string message) : Attribute
{
    public string Message { get; } = message;

    public abstract bool IsValid(object? value);
}

public sealed class NotBlankAttribute(string message) : FieldRuleAttribute(message)
{
    public override bool IsValid(object? value) => value is string s && TextNormalizer.Trim(s).Length > 0;
}

public sealed class SizeAttribute(string message) : FieldRuleAttribute(message)
{
    public int Min { get; init; }

    public int Max { get; init; } = int.MaxValue;

    public override bool IsValid(object? value) => value is not string s || (s.Length >= Min && s.Length <= Max);
}

public sealed class EmailAttribute(string message) : FieldRuleAttribute(message)
{
    public override bool IsValid(object? value) => value is not string s || EmailAddressValidator.IsValid(s);
}

public sealed class AssertTrueAttribute(string message) : FieldRuleAttribute(message)
{
    public override bool IsValid(object? value) => value is not bool b || b;
}
