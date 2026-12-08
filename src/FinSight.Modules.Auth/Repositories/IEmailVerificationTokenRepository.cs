using FinSight.Modules.Auth.Entities;

namespace FinSight.Modules.Auth.Repositories;

internal interface IEmailVerificationTokenRepository
{
    // Tıklamada: gelen ham token hash'lenir, bu hash ile aranır (uk_..._token_hash index'i). İzlenir (dirty checking ile used_at yazılır)
    Task<EmailVerificationToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    // Aynı arama, ama yalnız sahibinin id'si ve İZLENMEZ: Verify kullanıcı kilidini almak için önce userId'yi bilmek zorunda; kilitten
    // sonra token izlenerek TAZE okunur (izlenen bayat bir kopya, kilidi beklerken silinen token'ı hâlâ "var" gösterirdi)
    Task<long?> FindUserIdByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);

    // Kullanıcının kullanılmamış token'ı (partial unique index sayesinde en fazla 1). "Tekrar gönder" bekleme kontrolü için
    Task<EmailVerificationToken?> FindByUserIdAndUsedAtIsNullAsync(long userId, CancellationToken cancellationToken);

    // "Tekrar gönder": kullanıcının kullanılmamış token'larını TEK SQL ile HEMEN siler. Dönüş: silinen satır sayısı. Transaction içinde çağrılmalı
    Task<int> DeleteUnusedByUserIdAsync(long userId, CancellationToken cancellationToken);

    void Add(EmailVerificationToken token);

    // JPA flush karşılığı: bekleyen INSERT hemen yazılır (unique ihlali burada patlar)
    Task SaveChangesAsync(CancellationToken cancellationToken);

    // Kullanıcı başına transaction kapsamlı advisory lock (pg_advisory_xact_lock): aynı kullanıcının doğrulama maili istekleri SIRAYA girer.
    // Java hatası #4: kilitsiz iki eşzamanlı "tekrar gönder" aynı anda bekleme kontrolünü geçip partial unique index'e çarpar (500)
    Task LockUserAsync(long userId, CancellationToken cancellationToken);
}
