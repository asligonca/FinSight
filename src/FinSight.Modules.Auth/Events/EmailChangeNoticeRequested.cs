using FinSight.SharedKernel.Persistence;

namespace FinSight.Modules.Auth.Events;

public sealed record EmailChangeNoticeRequested(long UserId, string CurrentEmail, string NewEmail) : IHasUserId
{
    public override string ToString() => $"EmailChangeNoticeRequested[userId={UserId}]";
}
