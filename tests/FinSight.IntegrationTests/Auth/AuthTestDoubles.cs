using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;

namespace FinSight.IntegrationTests.Auth;

// N katılımcı aynı noktaya varana kadar bekler: eşzamanlılık testlerinde iki isteğin YARIŞA GİRDİĞİNİ kanıtlamak için (zamanlamaya güvenmeden)
public sealed class AsyncBarrier(int participants)
{
    private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrived;

    public Task SignalAndWaitAsync()
    {
        if (Interlocked.Increment(ref _arrived) >= participants)
        {
            _all.TrySetResult();
        }
        return _all.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }
}

// Commit sonrası olayları toplar (Spring @TransactionalEventListener testlerinin karşılığı)
public sealed class EventCollector<T> : IAfterCommitHandler<T>
{
    private readonly List<T> _events = [];

    public IReadOnlyList<T> Events
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    public Task HandleAsync(T domainEvent, CancellationToken cancellationToken)
    {
        lock (_events)
        {
            _events.Add(domainEvent);
        }
        return Task.CompletedTask;
    }
}

// Refresh token okunduktan HEMEN sonra bekler: iki istek de "kullanılmamış" görür, sonra atomik UPDATE'e yarışarak girer
internal sealed class BarrierRefreshTokenRepository(IRefreshTokenRepository inner, AsyncBarrier barrier) : IRefreshTokenRepository
{
    public async Task<RefreshToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var token = await inner.FindByTokenHashAsync(tokenHash, cancellationToken);
        await barrier.SignalAndWaitAsync();
        return token;
    }

    public void Add(RefreshToken token) => inner.Add(token);

    public Task LockUserAsync(long userId, CancellationToken cancellationToken) => inner.LockUserAsync(userId, cancellationToken);

    public Task<int> MarkUsedIfUnusedAsync(long id, DateTimeOffset now, CancellationToken cancellationToken) => inner.MarkUsedIfUnusedAsync(id, now, cancellationToken);

    public Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) => inner.RevokeFamilyAsync(familyId, now, cancellationToken);

    public Task<int> RevokeAllForUserAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken) => inner.RevokeAllForUserAsync(userId, now, cancellationToken);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) => inner.DeleteExpiredAsync(now, cancellationToken);
}

// Kilit isteği (LockUserAsync) ya da silme (DeleteUnused) NOKTASINDA iki isteği buluşturur; ikincisi hangi noktada bekleyeceğini seçer
internal sealed class BarrierVerificationTokenRepository(
    IEmailVerificationTokenRepository inner, AsyncBarrier barrier, bool beforeLock) : IEmailVerificationTokenRepository
{
    public Task<EmailVerificationToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) => inner.FindByTokenHashAsync(tokenHash, cancellationToken);

    public Task<long?> FindUserIdByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) => inner.FindUserIdByTokenHashAsync(tokenHash, cancellationToken);

    public Task<EmailVerificationToken?> FindByUserIdAndUsedAtIsNullAsync(long userId, CancellationToken cancellationToken) => inner.FindByUserIdAndUsedAtIsNullAsync(userId, cancellationToken);

    public async Task<int> DeleteUnusedByUserIdAsync(long userId, CancellationToken cancellationToken)
    {
        var deleted = await inner.DeleteUnusedByUserIdAsync(userId, cancellationToken);
        if (!beforeLock)
        {
            await barrier.SignalAndWaitAsync();
        }
        return deleted;
    }

    public void Add(EmailVerificationToken token) => inner.Add(token);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);

    public async Task LockUserAsync(long userId, CancellationToken cancellationToken)
    {
        if (beforeLock)
        {
            await barrier.SignalAndWaitAsync();
        }
        await inner.LockUserAsync(userId, cancellationToken);
    }
}

// Token ilk okunduktan HEMEN sonra (Verify'ın kilitsiz ön okuması) bir kez araya girer: orada başka bir işlem (resend) tamamlanır
internal sealed class HookedVerificationTokenRepository(
    IEmailVerificationTokenRepository inner, Func<Task> afterFirstRead) : IEmailVerificationTokenRepository
{
    private int _fired;

    private async Task FireOnceAsync()
    {
        if (Interlocked.Exchange(ref _fired, 1) == 0)
        {
            await afterFirstRead();
        }
    }

    public async Task<EmailVerificationToken?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var token = await inner.FindByTokenHashAsync(tokenHash, cancellationToken);
        await FireOnceAsync();
        return token;
    }

    public async Task<long?> FindUserIdByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var userId = await inner.FindUserIdByTokenHashAsync(tokenHash, cancellationToken);
        await FireOnceAsync();
        return userId;
    }

    public Task<EmailVerificationToken?> FindByUserIdAndUsedAtIsNullAsync(long userId, CancellationToken cancellationToken) => inner.FindByUserIdAndUsedAtIsNullAsync(userId, cancellationToken);

    public Task<int> DeleteUnusedByUserIdAsync(long userId, CancellationToken cancellationToken) => inner.DeleteUnusedByUserIdAsync(userId, cancellationToken);

    public void Add(EmailVerificationToken token) => inner.Add(token);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);

    public Task LockUserAsync(long userId, CancellationToken cancellationToken) => inner.LockUserAsync(userId, cancellationToken);
}

// Email değişikliği onaylandıktan HEMEN sonra (commit'ten önce) başka biri aynı adresi alır: Java hatası #5'in yarışı
internal sealed class RacingUserService(IUserService inner, Func<Task> afterConfirm) : IUserService
{
    public Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default) => inner.ExistsByEmailAsync(email, cancellationToken);

    public Task<CreatedUser> CreateUserAsync(string firstName, string? lastName, string email, CancellationToken cancellationToken = default)
        => inner.CreateUserAsync(firstName, lastName, email, cancellationToken);

    public Task<long?> FindIdByEmailAsync(string email, CancellationToken cancellationToken = default) => inner.FindIdByEmailAsync(email, cancellationToken);

    public Task<UserProfile> GetProfileAsync(long userId, CancellationToken cancellationToken = default) => inner.GetProfileAsync(userId, cancellationToken);

    public Task<UserProfile> UpdateProfileAsync(long userId, ProfileUpdate update, CancellationToken cancellationToken = default)
        => inner.UpdateProfileAsync(userId, update, cancellationToken);

    public Task<EmailStatus?> FindEmailStatusAsync(long userId, CancellationToken cancellationToken = default) => inner.FindEmailStatusAsync(userId, cancellationToken);

    public Task MarkEmailVerifiedAsync(long userId, CancellationToken cancellationToken = default) => inner.MarkEmailVerifiedAsync(userId, cancellationToken);

    public Task<string> RequestEmailChangeAsync(long userId, string newEmail, CancellationToken cancellationToken = default)
        => inner.RequestEmailChangeAsync(userId, newEmail, cancellationToken);

    public async Task<bool> ConfirmPendingEmailAsync(long userId, CancellationToken cancellationToken = default)
    {
        var confirmed = await inner.ConfirmPendingEmailAsync(userId, cancellationToken);
        await afterConfirm();
        return confirmed;
    }

    public Task<DateTimeOffset?> FindDeletionRequestedAtAsync(long userId, CancellationToken cancellationToken = default)
        => inner.FindDeletionRequestedAtAsync(userId, cancellationToken);

    public Task RequestDeletionAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken = default)
        => inner.RequestDeletionAsync(userId, now, cancellationToken);

    public Task RestoreAsync(long userId, CancellationToken cancellationToken = default) => inner.RestoreAsync(userId, cancellationToken);

    public Task<int> PurgeDeletedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
        => inner.PurgeDeletedBeforeAsync(cutoff, cancellationToken);

    public Task<int> PurgeUnverifiedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
        => inner.PurgeUnverifiedBeforeAsync(cutoff, cancellationToken);
}

// İlk `participants` çağrıyı bariyerde bekletir; sonraki (yeniden deneme) çağrılar beklemeden geçer
public sealed class BarrierGate(int participants)
{
    private readonly AsyncBarrier _barrier = new(participants);
    private int _calls;

    public Task PassAsync() => Interlocked.Increment(ref _calls) <= participants ? _barrier.SignalAndWaitAsync() : Task.CompletedTask;
}

// Yarışı deterministik kurar: iki istek de "kayıt yok" okuyup birlikte yazmaya geçer.
// waitOnGoogleLookup: Google sub araması sonrası bekle (ilk Google girişi); waitOnLocalLookup: LOCAL kimlik araması sonrası bekle (şifre belirleme)
internal sealed class BarrierUserIdentityRepository(
    IUserIdentityRepository inner, BarrierGate gate, bool waitOnGoogleLookup = false, bool waitOnLocalLookup = false) : IUserIdentityRepository
{
    public async Task<UserIdentity?> FindByUserIdAndProviderAsync(long userId, AuthProvider provider, CancellationToken cancellationToken)
    {
        var identity = await inner.FindByUserIdAndProviderAsync(userId, provider, cancellationToken);
        if (waitOnLocalLookup && provider == AuthProvider.LOCAL)
        {
            await gate.PassAsync();
        }
        return identity;
    }

    public async Task<UserIdentity?> FindByProviderAndProviderUserIdAsync(AuthProvider provider, string providerUserId, CancellationToken cancellationToken)
    {
        var identity = await inner.FindByProviderAndProviderUserIdAsync(provider, providerUserId, cancellationToken);
        if (waitOnGoogleLookup)
        {
            await gate.PassAsync();
        }
        return identity;
    }

    public Task<IReadOnlyList<UserIdentity>> FindAllByUserIdAsync(long userId, CancellationToken cancellationToken)
        => inner.FindAllByUserIdAsync(userId, cancellationToken);

    public void Add(UserIdentity identity) => inner.Add(identity);

    public Task<int> DeleteByUserIdAndProviderAsync(long userId, AuthProvider provider, CancellationToken cancellationToken)
        => inner.DeleteByUserIdAndProviderAsync(userId, provider, cancellationToken);
}
