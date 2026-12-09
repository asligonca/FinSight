using FinSight.SharedKernel.Persistence;

namespace FinSight.Modules.Auth.Events;

public sealed record VerificationEmailRequested(long UserId, string Email, string RawToken, VerificationPurpose Purpose) : IHasUserId
{
    public override string ToString() => $"VerificationEmailRequested[userId={UserId}, purpose={Purpose}]";
}
