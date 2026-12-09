namespace FinSight.Modules.User.Services;

public sealed class AccountDeletionPolicy(TimeSpan grace, TimeSpan? unverifiedTtl = null)
{
    private readonly TimeSpan _unverifiedTtl = unverifiedTtl ?? TimeSpan.FromDays(7);

    public DateTimeOffset UnverifiedCutoff(DateTimeOffset now) => now - _unverifiedTtl;

    public DateTimeOffset PurgeAt(DateTimeOffset deletionRequestedAt) => deletionRequestedAt + grace;

    public DateTimeOffset PurgeCutoff(DateTimeOffset now) => now - grace;
}
