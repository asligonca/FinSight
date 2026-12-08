namespace FinSight.Modules.Auth.Exceptions;

public sealed class VerificationResendTooSoonException(long retryAfterSeconds) : Exception("Doğrulama maili çok sık istendi")
{
    public long RetryAfterSeconds { get; } = retryAfterSeconds;
}
