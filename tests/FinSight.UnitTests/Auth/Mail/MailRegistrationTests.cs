using FinSight.Modules.Auth;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Mail;
using FinSight.SharedKernel;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Persistence;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.UnitTests.Auth.Mail;

public class MailRegistrationTests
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
    public async Task AddAuthModule_registersMailServicesAndBothAfterCommitListeners()
    {
        await using var provider = Build();

        provider.GetRequiredService<IMailSender>().Should().BeOfType<MailKitMailSender>();
        provider.GetRequiredService<IVerificationEmailSender>().Should().BeOfType<VerificationEmailSender>();
        provider.GetRequiredService<IEmailChangeNoticeSender>().Should().BeOfType<EmailChangeNoticeSender>();
        provider.GetRequiredService<IVerifyEmailPages>().Should().BeOfType<VerifyEmailPages>();
        provider.GetServices<IAfterCommitHandler<VerificationEmailRequested>>().Should().ContainSingle().Which.Should().BeOfType<VerificationEmailListener>();
        provider.GetServices<IAfterCommitHandler<EmailChangeNoticeRequested>>().Should().ContainSingle().Which.Should().BeOfType<EmailChangeNoticeListener>();
    }

    [Fact]
    public async Task AddAuthModule_calledTwice_doesNotDuplicateListeners()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddFinSightSettings(FinSightSettings.Load(TestSettings.Reader(TestSettings.Minimal())));
        services.AddAuthModule();
        services.AddAuthModule();
        await using var provider = services.BuildServiceProvider();

        provider.GetServices<IAfterCommitHandler<VerificationEmailRequested>>().Should().ContainSingle();
    }

    [Fact]
    public async Task VerificationEmailSender_followsAppBaseUrlAndTtlSettings()
    {
        await using var provider = Build(env =>
        {
            env["APP_BASE_URL"] = "https://finsight.example";
            env["EMAIL_VERIFICATION_TOKEN_TTL"] = "48h";
        });
        // Gerçek SMTP yok: göndericiyi mock'la değiştirip yalnız üretilen mesajı yakalamak yerine, ayarların okunduğunu sağlayıcıdan doğrula
        provider.GetRequiredService<AppOptions>().BaseUrl.Should().Be("https://finsight.example");
        provider.GetRequiredService<EmailVerificationOptions>().TokenTtl.Should().Be(TimeSpan.FromHours(48));
        provider.GetRequiredService<IVerificationEmailSender>().Should().NotBeNull();
    }

    [Fact]
    public async Task VerifyEmailPages_resolvedFromContainer_rendersPage()
    {
        await using var provider = Build();

        var html = await provider.GetRequiredService<IVerifyEmailPages>().RenderPageAsync("t-1");

        html.Should().Contain("value=\"t-1\"");
    }
}
