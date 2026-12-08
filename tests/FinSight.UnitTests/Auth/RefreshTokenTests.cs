using FinSight.Modules.Auth.Entities;

namespace FinSight.UnitTests.Auth;

// Java RefreshTokenTest
public class RefreshTokenTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T12:00:00Z");
    private static readonly DateTimeOffset Expires = DateTimeOffset.Parse("2026-12-21T12:00:00Z");
    private static readonly DateTimeOffset FamilyExpires = DateTimeOffset.Parse("2027-01-06T12:00:00Z");

    private static RefreshToken NewToken() => RefreshToken.Issue(1L, Guid.NewGuid(), "hash", Expires, FamilyExpires);

    [Fact]
    public void NewToken_isActive()
    {
        NewToken().IsActive(Now).Should().BeTrue();
    }

    [Fact]
    public void IsExpired_atOwnExpiryInstant_isTrue()
    {
        NewToken().IsExpired(Expires).Should().BeTrue();
        NewToken().IsExpired(Expires.AddSeconds(-1)).Should().BeFalse();
    }

    [Fact]
    public void IsExpired_afterFamilyAbsoluteLimit_isTrueEvenIfOwnExpiryWouldAllow()
    {
        // token'ın kendi süresi ailenin mutlak süresinden sonra (normalde olmaz, savunma amaçlı)
        var token = RefreshToken.Issue(1L, Guid.NewGuid(), "hash", FamilyExpires.AddSeconds(60), FamilyExpires);

        token.IsExpired(FamilyExpires).Should().BeTrue();
    }

    [Fact]
    public void MarkUsed_makesTokenInactive()
    {
        var token = NewToken();

        token.MarkUsed(Now);

        token.IsUsed.Should().BeTrue();
        token.UsedAt.Should().Be(Now);
        token.IsActive(Now).Should().BeFalse();
    }

    [Fact]
    public void MarkUsed_twice_throwsInvalidOperation()
    {
        var token = NewToken();
        token.MarkUsed(Now);

        var act = () => token.MarkUsed(Now);

        act.Should().Throw<InvalidOperationException>();
    }

    // ---------- C# ek ----------

    [Fact]
    public void RevokedToken_isNotActive()
    {
        var token = NewToken();
        typeof(RefreshToken).GetProperty(nameof(RefreshToken.RevokedAt))!.SetValue(token, Now.AddSeconds(-5));

        token.IsRevoked.Should().BeTrue();
        token.IsActive(Now).Should().BeFalse();
    }

    [Fact]
    public void Issue_withNullHash_throwsArgumentNullExceptionWithMessage()
    {
        var act = () => RefreshToken.Issue(1L, Guid.NewGuid(), null!, Expires, FamilyExpires);

        act.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("tokenHash zorunlu");
    }
}
