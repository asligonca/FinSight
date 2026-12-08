using FinSight.Modules.Auth;
using FinSight.Modules.Auth.Security;
using FinSight.SharedKernel;
using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.UnitTests.Auth;

public class AuthModuleRegistrationTests
{
    private static ServiceProvider Build(Action<Dictionary<string, string>>? configure = null)
    {
        var env = TestSettings.Minimal();
        configure?.Invoke(env);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFinSightSettings(FinSightSettings.Load(TestSettings.Reader(env)));
        services.AddAuthModule();
        return services.BuildServiceProvider(validateScopes: true);
    }

    [Fact]
    public void AllSecurityServices_resolve_andJwtServiceUsesTheConfiguredTtl()
    {
        using var provider = Build(env => env["JWT_ACCESS_TOKEN_TTL"] = "10m");

        provider.GetRequiredService<IJwtService>().AccessTokenTtlSeconds.Should().Be(600);
        provider.GetRequiredService<IPasswordHasher>().Should().BeOfType<BCryptPasswordHasher>();
        provider.GetRequiredService<IVerificationTokenGenerator>().Should().BeOfType<VerificationTokenGenerator>();
        provider.GetRequiredService<RefreshCookieFactory>().Clear().Secure.Should().BeTrue();
    }

    [Fact]
    public void RefreshCookieFactory_followsTheCookieSettings()
    {
        using var provider = Build(env =>
        {
            env["REFRESH_COOKIE_SECURE"] = "false";
            env["REFRESH_COOKIE_SAME_SITE"] = "None";
        });

        var cookie = provider.GetRequiredService<RefreshCookieFactory>().Clear();

        cookie.Secure.Should().BeFalse();
        cookie.SameSite.Should().Be("None");
    }

    [Fact]
    public void GoogleVerifier_isDisabledWithoutClientId_andEnabledWithOne()
    {
        using (var disabled = Build())
        {
            disabled.GetRequiredService<IGoogleIdTokenVerifier>().IsConfigured.Should().BeFalse();
        }

        using var enabled = Build(env => env["GOOGLE_CLIENT_ID"] = "abc.apps.googleusercontent.com");
        enabled.GetRequiredService<IGoogleIdTokenVerifier>().IsConfigured.Should().BeTrue();
        enabled.GetRequiredService<IGoogleSigningKeySource>().Should().BeOfType<HttpGoogleSigningKeySource>();
    }

    [Fact]
    public void RefreshTokenCleanup_isRegisteredAsHostedService_andJobResolvesPerScope()
    {
        using var provider = Build();

        provider.GetServices<Microsoft.Extensions.Hosting.IHostedService>()
            .Should().ContainSingle(h => h.GetType().Name == "RefreshTokenCleanupBackgroundService");
        // İş gövdesi DbContext'e bağlı servise dayanır: kapsam başına (scoped) kayıtlı, singleton değil
        var services = new ServiceCollection();
        services.AddAuthModule();
        services.Should().ContainSingle(d => d.ServiceType.Name == "RefreshTokenCleanupJob" && d.Lifetime == ServiceLifetime.Scoped);
    }
}
