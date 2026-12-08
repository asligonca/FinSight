using FinSight.SharedKernel.Persistence;

namespace FinSight.Modules.Auth.Events;

/// <summary>
/// Email değişikliği istendi: ESKİ (hâlâ geçerli) adrese "bu sen değilsen şifreni değiştir" uyarısı gider.
/// Hesabı ele geçiren biri emaili sessizce değiştiremesin. ToString() adresleri göstermez.
/// </summary>
public sealed record EmailChangeNoticeRequested(long UserId, string CurrentEmail, string NewEmail) : IHasUserId
{
    public override string ToString() => $"EmailChangeNoticeRequested[userId={UserId}]";
}
