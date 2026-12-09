using FinSight.Modules.User.Dtos;

namespace FinSight.Modules.User.Services;

public interface IUserService
{
    Task<bool> ExistsByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<CreatedUser> CreateUserAsync(string firstName, string? lastName, string email, CancellationToken cancellationToken = default);

    Task<long?> FindIdByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<UserProfile> GetProfileAsync(long userId, CancellationToken cancellationToken = default);

    Task<UserProfile> UpdateProfileAsync(long userId, ProfileUpdate update, CancellationToken cancellationToken = default);

    Task<EmailStatus?> FindEmailStatusAsync(long userId, CancellationToken cancellationToken = default);

    Task MarkEmailVerifiedAsync(long userId, CancellationToken cancellationToken = default);

    Task<string> RequestEmailChangeAsync(long userId, string newEmail, CancellationToken cancellationToken = default);

    Task<bool> ConfirmPendingEmailAsync(long userId, CancellationToken cancellationToken = default);

    Task<DateTimeOffset?> FindDeletionRequestedAtAsync(long userId, CancellationToken cancellationToken = default);

    Task RequestDeletionAsync(long userId, DateTimeOffset now, CancellationToken cancellationToken = default);

    Task RestoreAsync(long userId, CancellationToken cancellationToken = default);

    Task<int> PurgeDeletedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);

    Task<int> PurgeUnverifiedBeforeAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default);
}
