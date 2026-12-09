namespace FinSight.Modules.Auth.Exceptions;

public sealed class AccountPendingDeletionException(DateTimeOffset purgeAt) : Exception("Hesap silinme bekliyor")
{
    public DateTimeOffset PurgeAt { get; } = purgeAt;
}
