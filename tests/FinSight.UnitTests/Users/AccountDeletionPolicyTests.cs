using FinSight.Modules.User.Services;

namespace FinSight.UnitTests.Users;

// Java AccountDeletionPolicyTest
public class AccountDeletionPolicyTests
{
    private readonly AccountDeletionPolicy _policy = new(TimeSpan.FromDays(30));

    [Fact]
    public void PurgeAt_isRequestTimePlusGracePeriod()
    {
        _policy.PurgeAt(DateTimeOffset.Parse("2026-12-05T12:00:00Z"))
            .Should().Be(DateTimeOffset.Parse("2027-01-04T12:00:00Z"));
    }

    [Fact]
    public void PurgeCutoff_isNowMinusGracePeriod()
    {
        _policy.PurgeCutoff(DateTimeOffset.Parse("2027-01-04T12:00:00Z"))
            .Should().Be(DateTimeOffset.Parse("2026-12-05T12:00:00Z"));
    }
}
