using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Repositories;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Text;
using Microsoft.EntityFrameworkCore;
using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.Modules.User.Services;

internal sealed class UserService(IUserRepository users, IUnitOfWork unitOfWork) : IUserService
{
    private const string EmailUniqueConstraint = "uk_users_email";
    private const string PhoneUniqueConstraint = "uk_users_phone";

    public Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default)
        => users.ExistsByEmailAsync(Normalize(email), cancellationToken);

    public Task<CreatedUser> CreateUserAsync(string firstName, string? lastName, string email, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var normalizedEmail = Normalize(email);
            var user = UserEntity.Create(firstName, lastName, normalizedEmail);
            users.Add(user);
            try
            {
                // Java IDENTITY'de save() INSERT'i hemen yazar; EF'te de burada yazılır ki ihlal bu try içinde yakalansın
                await users.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, EmailUniqueConstraint))
            {
                throw new EmailAlreadyExistsException(normalizedEmail);
            }
            return new CreatedUser(user.Id, user.Email);
        }, cancellationToken);

    public Task<long?> FindIdByEmailAsync(string email, CancellationToken cancellationToken = default)
        => users.FindIdByEmailAsync(Normalize(email), cancellationToken);

    // Java: email.trim().toLowerCase(Locale.ROOT). 'İ' -> "i̇" gibi Java'ya özgü büyük/küçük harf kuralı JavaCase'te (karar #2)
    private static string Normalize(string email) => JavaCase.Lower(JavaString.Trim(email));

    public async Task<UserProfile> GetProfileAsync(long userId, CancellationToken cancellationToken = default)
        => ToProfile(await RequireAsync(userId, cancellationToken));

    // Sadece gönderilen alanlar değişir (dirty checking). Telefon başkasındaysa uk_users_phone flush'ta patlar, 409'a çevrilir
    public Task<UserProfile> UpdateProfileAsync(long userId, ProfileUpdate update, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var user = await RequireAsync(userId, ct);

            if (update.FirstName is not null)
            {
                user.ChangeFirstName(update.FirstName.Value!);
            }
            if (update.LastName is not null)
            {
                user.ChangeLastName(update.LastName.Value);
            }
            if (update.Phone is not null)
            {
                user.ChangePhone(update.Phone.Value);
            }
            if (update.Birthday is not null)
            {
                user.ChangeBirthday(update.Birthday.Value);
            }

            try
            {
                await users.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (PostgresErrors.IsUniqueViolation(e, PhoneUniqueConstraint))
            {
                throw new PhoneAlreadyExistsException();
            }
            return ToProfile(user);
        }, cancellationToken);

    private static UserProfile ToProfile(UserEntity user) => new(
        user.Id,
        user.FirstName,
        user.LastName,
        user.Email,
        user.PendingEmail,
        user.Phone,
        user.Birthday,
        user.EmailVerified,
        user.CreatedAt);

    public async Task<EmailStatus?> FindEmailStatusAsync(long userId, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByIdAsync(userId, cancellationToken);
        return user is null ? null : new EmailStatus(user.Email, user.EmailVerified, user.PendingEmail);
    }

    // Dirty checking: ayrıca kaydetme yok, UPDATE unit of work commit'inde yazılır
    public Task MarkEmailVerifiedAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct => (await RequireAsync(userId, ct)).VerifyEmail(), cancellationToken);

    // ---------- Email değişikliği (pending_email) ----------

    public Task<string> RequestEmailChangeAsync(long userId, string newEmail, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var normalized = Normalize(newEmail);
            var user = await RequireAsync(userId, ct);
            if (await users.ExistsByEmailAsync(normalized, ct))
            {
                throw new EmailAlreadyExistsException(normalized);
            }
            user.RequestEmailChange(normalized);
            return normalized;
        }, cancellationToken);

    // Unique ihlalini beklemek yerine önceden bakılır: flush hatası transaction'ı rollback-only yapar,
    // token'ın "kullanıldı" işareti de kaybolurdu
    public Task<bool> ConfirmPendingEmailAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct =>
        {
            var user = await RequireAsync(userId, ct);
            var pending = user.PendingEmail;
            if (pending is null || await users.ExistsByEmailAsync(pending, ct))
            {
                return false;
            }
            user.ConfirmPendingEmail();
            return true;
        }, cancellationToken);

    // ---------- Hesap silme (soft delete + bekleme süresi) ----------

    // Silme isteği verilmişse ne zaman verildiği, yoksa null. auth modülü User entity'sini görmez
    public async Task<DateTimeOffset?> FindDeletionRequestedAtAsync(long userId, CancellationToken cancellationToken = default)
        => (await users.FindByIdAsync(userId, cancellationToken))?.DeletedAt;

    public Task RequestDeletionAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct => (await RequireAsync(userId, ct)).RequestDeletion(now), cancellationToken);

    public Task RestoreAsync(long userId, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(async ct => (await RequireAsync(userId, ct)).Restore(), cancellationToken);

    // Toplu DELETE'in transaction içinde çalışması gerekir (Java @Transactional)
    public Task<int> PurgeDeletedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(ct => users.DeleteByDeletedAtBeforeAsync(cutoff, ct), cancellationToken);

    public Task<int> PurgeUnverifiedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
        => unitOfWork.ExecuteAsync(ct => users.DeleteUnverifiedCreatedBeforeAsync(cutoff, ct), cancellationToken);

    private async Task<UserEntity> RequireAsync(long userId, CancellationToken cancellationToken)
        => await users.FindByIdAsync(userId, cancellationToken) ?? throw new UserNotFoundException(userId);
}
