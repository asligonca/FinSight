using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Dtos;
using FinSight.IntegrationTests.Users;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.Modules.User.Repositories;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NSubstitute;
using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.IntegrationTests.Auth;

public static class AuthTestSupport
{
    public static readonly TimeSpan RefreshTtl = TimeSpan.FromDays(14);
    public static readonly TimeSpan RefreshAbsoluteTtl = TimeSpan.FromDays(30);
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    // Gerçek User + Auth modeli (V1..V5), repository'ler ve servisler. Dış dünya (JWT, Google) sahte; commit sonrası olaylar toplanır
    public static TestHarness CreateHarness(
        TestDatabase database,
        DateTimeOffset? now = null,
        Action<IServiceCollection>? configure = null)
        => TestHarness.Create(database, modelNamespace: null, now: now, configure: services =>
        {
            services.AddEntityConfigurations(typeof(UserEntity).Assembly);
            services.AddEntityConfigurations(typeof(FinSight.Modules.Auth.ModuleRegistration).Assembly);

            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IUserService, UserService>();
            services.AddSingleton(new AccountDeletionPolicy(TimeSpan.FromDays(30)));

            services.AddScoped<IUserIdentityRepository, UserIdentityRepository>();
            services.AddScoped<IEmailVerificationTokenRepository, EmailVerificationTokenRepository>();
            services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
            services.AddSingleton<IVerificationTokenGenerator, VerificationTokenGenerator>();
            services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
            services.AddSingleton(new RefreshTokenOptions { Ttl = RefreshTtl, AbsoluteTtl = RefreshAbsoluteTtl });
            services.AddSingleton(new EmailVerificationOptions { TokenTtl = TimeSpan.FromHours(24), ResendCooldown = Cooldown });

            var jwt = Substitute.For<IJwtService>();
            jwt.GenerateAccessToken(Arg.Any<long>(), Arg.Any<bool>()).Returns(c => $"access-{c.ArgAt<long>(0)}-{c.ArgAt<bool>(1)}");
            jwt.AccessTokenTtlSeconds.Returns(300L);
            services.AddSingleton(jwt);
            services.AddSingleton(Substitute.For<IGoogleIdTokenVerifier>());

            services.AddScoped<IRefreshTokenService, RefreshTokenService>();
            services.AddScoped<IEmailVerificationService, EmailVerificationService>();
            services.AddScoped<IAuthService, AuthService>();
            services.AddScoped<IGoogleAuthService, GoogleAuthService>();

            configure?.Invoke(services);
        });

    // Eski "oturum ya da null" okunuşu: Invalid ve LostRace ayrımına bakmayan testler için
    public static async Task<RotatedSession?> SessionAsync(this Task<RotationResult> result) => (await result).Session;

    public static async Task<AuthSession?> SessionAsync(this Task<RefreshResult> result) => (await result).Session;

    public static async Task<T> WithScopeAsync<T>(TestHarness harness, Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = harness.CreateScope();   // her çağrı yeni kapsam = yeni DbContext (istek başına)
        return await action(scope.ServiceProvider);
    }

    public static Task WithScopeAsync(TestHarness harness, Func<IServiceProvider, Task> action)
        => WithScopeAsync(harness, async sp =>
        {
            await action(sp);
            return 0;
        });

    // Ham SQL'in bir kısıt ihlaliyle patlamasını bekler; PostgresException'ı (SqlState + ConstraintName) döndürür
    public static async Task<PostgresException> ExpectViolationAsync(TestDatabase db, string sql, params (string Name, object Value)[] parameters)
    {
        try
        {
            await db.ExecuteAsync(sql, parameters);
        }
        catch (PostgresException e)
        {
            return e;
        }
        throw new InvalidOperationException("Beklenen kısıt ihlali olmadı: " + sql);
    }

    public static async Task<long> InsertLocalIdentityAsync(TestDatabase db, long userId, string hash = "hash")
        => await db.ScalarAsync<long>(
            "INSERT INTO user_identities (user_id, provider, password_hash) VALUES (@u, 'LOCAL', @h) RETURNING id", ("u", userId), ("h", hash));

    public static async Task<long> InsertRefreshTokenAsync(
        TestDatabase db, long userId, Guid family, string hash, DateTimeOffset expiresAt, DateTimeOffset familyExpiresAt,
        DateTimeOffset? usedAt = null, DateTimeOffset? revokedAt = null)
        => await db.ScalarAsync<long>(
            "INSERT INTO refresh_tokens (user_id, family_id, token_hash, expires_at, family_expires_at, used_at, revoked_at) "
            + "VALUES (@u, @f, @h, @e, @fe, @used, @rev) RETURNING id",
            ("u", userId), ("f", family), ("h", hash), ("e", expiresAt), ("fe", familyExpiresAt),
            ("used", (object?)usedAt ?? DBNull.Value), ("rev", (object?)revokedAt ?? DBNull.Value));

    public static async Task<long> InsertVerificationTokenAsync(
        TestDatabase db, long userId, string email, string hash, DateTimeOffset expiresAt, DateTimeOffset? usedAt = null, DateTimeOffset? createdAt = null)
        => await db.ScalarAsync<long>(
            "INSERT INTO email_verification_tokens (user_id, email, token_hash, expires_at, used_at, created_at) "
            + "VALUES (@u, @m, @h, @e, @used, COALESCE(@c, now())) RETURNING id",
            ("u", userId), ("m", email), ("h", hash), ("e", expiresAt),
            ("used", (object?)usedAt ?? DBNull.Value), ("c", (object?)createdAt ?? DBNull.Value));

    public static Task<long> InsertUserAsync(TestDatabase db, string email, bool verified = false)
        => db.ScalarAsync<long>("INSERT INTO users (first_name, email, email_verified) VALUES ('Ayşe', @e, @v) RETURNING id", ("e", email), ("v", verified));
}
