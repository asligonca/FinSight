namespace FinSight.Modules.Auth.Exceptions;

// Şifre DOĞRU ama hesap silinme bekliyor. Yanlış şifrede bu exception atılmaz (hesabın varlığı sızmasın)
public sealed class AccountPendingDeletionException(DateTimeOffset purgeAt) : Exception("Hesap silinme bekliyor")
{
    public DateTimeOffset PurgeAt { get; } = purgeAt;
}
