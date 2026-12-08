using FinSight.Modules.User.Jobs;
using FinSight.Modules.User.Services;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FinSight.UnitTests.Users;

// Java AccountPurgeJobTest
public class AccountPurgeJobTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2027-01-10T03:00:00Z");

    [Fact]
    public async Task PurgeExpiredAccounts_deletesAccountsRequestedBeforeNowMinusGracePeriod()
    {
        var userService = Substitute.For<IUserService>();
        var job = new AccountPurgeJob(userService, new AccountDeletionPolicy(TimeSpan.FromDays(30)),
            TestClock.Create(Now), NullLogger<AccountPurgeJob>.Instance);
        var expectedCutoff = DateTimeOffset.Parse("2026-12-11T03:00:00Z");
        userService.PurgeDeletedBeforeAsync(expectedCutoff, Arg.Any<CancellationToken>()).Returns(2);

        await job.PurgeExpiredAccountsAsync();

        await userService.Received(1).PurgeDeletedBeforeAsync(expectedCutoff, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PurgeExpiredAccounts_logsOnlyWhenSomethingWasPurged()
    {
        var userService = Substitute.For<IUserService>();
        var logger = new CapturingLogger<AccountPurgeJob>();
        var job = new AccountPurgeJob(userService, new AccountDeletionPolicy(TimeSpan.FromDays(30)), TestClock.Create(Now), logger);

        userService.PurgeDeletedBeforeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(0);
        await job.PurgeExpiredAccountsAsync();
        logger.Entries.Should().BeEmpty();

        userService.PurgeDeletedBeforeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(2);
        await job.PurgeExpiredAccountsAsync();
        logger.Entries.Should().ContainSingle().Which.Message.Should().Be("Süresi dolan 2 hesap kalıcı silindi");
    }

    [Fact]
    public async Task PurgeExpiredAccounts_deletesUnverifiedAccountsCreatedBeforeNowMinusTtl()
    {
        var userService = Substitute.For<IUserService>();
        var logger = new CapturingLogger<AccountPurgeJob>();
        var job = new AccountPurgeJob(userService, new AccountDeletionPolicy(TimeSpan.FromDays(30), TimeSpan.FromDays(7)), TestClock.Create(Now), logger);
        var expectedCutoff = DateTimeOffset.Parse("2027-01-03T03:00:00Z");
        userService.PurgeUnverifiedBeforeAsync(expectedCutoff, Arg.Any<CancellationToken>()).Returns(3);

        await job.PurgeExpiredAccountsAsync();

        await userService.Received(1).PurgeUnverifiedBeforeAsync(expectedCutoff, Arg.Any<CancellationToken>());
        logger.Entries.Should().ContainSingle().Which.Message.Should().Be("E-postasını doğrulamayan 3 hesap silindi");
    }

    [Fact]
    public void Policy_unverifiedTtlDefaultsToSevenDays()
    {
        new AccountDeletionPolicy(TimeSpan.FromDays(30)).UnverifiedCutoff(Now).Should().Be(DateTimeOffset.Parse("2027-01-03T03:00:00Z"));
    }
}
