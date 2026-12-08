using FinSight.Modules.Auth.Jobs;
using FinSight.Modules.Auth.Services;
using FinSight.UnitTests.Support;
using NSubstitute;

namespace FinSight.UnitTests.Auth;

// Java'da RefreshTokenCleanupJob için test yok; AccountPurgeJobTest kalıbıyla yazıldı
public class RefreshTokenCleanupJobTests
{
    [Fact]
    public async Task PurgeExpiredTokens_delegatesToTheService()
    {
        var service = Substitute.For<IRefreshTokenService>();
        service.PurgeExpiredAsync(Arg.Any<CancellationToken>()).Returns(3);
        var job = new RefreshTokenCleanupJob(service, new CapturingLogger<RefreshTokenCleanupJob>());

        await job.PurgeExpiredTokensAsync();

        await service.Received(1).PurgeExpiredAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PurgeExpiredTokens_logsOnlyWhenSomethingWasPurged()
    {
        var service = Substitute.For<IRefreshTokenService>();
        var logger = new CapturingLogger<RefreshTokenCleanupJob>();
        var job = new RefreshTokenCleanupJob(service, logger);

        service.PurgeExpiredAsync(Arg.Any<CancellationToken>()).Returns(0);
        await job.PurgeExpiredTokensAsync();
        logger.Entries.Should().BeEmpty();

        service.PurgeExpiredAsync(Arg.Any<CancellationToken>()).Returns(5);
        await job.PurgeExpiredTokensAsync();
        logger.Entries.Should().ContainSingle().Which.Message.Should().Be("Süresi dolan 5 refresh token silindi");
    }
}
