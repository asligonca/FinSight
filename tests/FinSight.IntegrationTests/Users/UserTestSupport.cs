using FinSight.IntegrationTests.Support;
using FinSight.Modules.User.Repositories;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;
using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.IntegrationTests.Users;

public static class UserTestSupport
{
    // Gerçek User modeli (V1+V4) + repository + servis; test modeli (Variants) KAPALI
    public static TestHarness CreateHarness(TestDatabase database, DateTimeOffset? now = null)
        => TestHarness.Create(database, modelNamespace: null, now: now, configure: services =>
        {
            services.AddEntityConfigurations(typeof(UserEntity).Assembly);
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IUserService, UserService>();
        });

    public static async Task<long> InsertUserAsync(TestDatabase db, string email, string firstName = "Ayşe", string? phone = null, DateTimeOffset? deletedAt = null,
        bool emailVerified = false, DateTimeOffset? createdAt = null)
    {
        var id = await db.ScalarAsync<long>(
            "INSERT INTO users (first_name, email, phone, deleted_at, email_verified, created_at) VALUES (@f, @e, @p, @d, @v, COALESCE(@c, now())) RETURNING id",
            ("f", firstName), ("e", email), ("p", (object?)phone ?? DBNull.Value), ("d", (object?)deletedAt ?? DBNull.Value),
            ("v", emailVerified), ("c", (object?)createdAt ?? DBNull.Value));
        return id;
    }
}
