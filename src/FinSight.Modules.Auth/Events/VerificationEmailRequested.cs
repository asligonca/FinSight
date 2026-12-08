using FinSight.SharedKernel.Persistence;

namespace FinSight.Modules.Auth.Events;

/// <summary>
/// Transaction içinde yayınlanır, commit sonrası mail gönderilir.
/// ToString() ham token'ı ve email'i göstermez: yanlışlıkla loglanmasın.
/// </summary>
public sealed record VerificationEmailRequested(long UserId, string Email, string RawToken, VerificationPurpose Purpose) : IHasUserId
{
    public override string ToString() => $"VerificationEmailRequested[userId={UserId}, purpose={Purpose}]";
}
