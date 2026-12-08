namespace FinSight.Modules.Auth.Security;

public interface IJwtService
{
    // HS256 imzalı access token: iss=finsight, sub=userId, iat, exp, email_verified.
    // email_verified, token çıktığı andaki durumdur (en çok access TTL kadar bayat kalır): mail doğrulanınca frontend
    // 403 EMAIL_NOT_VERIFIED alırsa refresh yapar, taze claim gelir. userId Java'da Long idi (null -> NPE); C#'ta long olduğu
    // için "null userId" derleme zamanında imkansızdır (sessiz "null" yazma hatası türü baştan yok).
    string GenerateAccessToken(long userId, bool emailVerified);

    long AccessTokenTtlSeconds { get; }
}
