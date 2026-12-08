using FinSight.Modules.Auth.Entities;

namespace FinSight.UnitTests.Auth;

// Java EmailVerificationTokenTest
public class EmailVerificationTokenTests
{
    private const string Email = "asligonca@gmail.com";
    private static readonly DateTimeOffset ExpiresAt = DateTimeOffset.Parse("2026-12-05T12:00:00Z");

    private static EmailVerificationToken NewToken() => EmailVerificationToken.Issue(1L, Email, "token-hash", ExpiresAt);

    // ---------- IsExpired() : sınır değerleri ----------

    [Fact]
    public void IsExpired_oneSecondBeforeExpiry_returnsFalse()
    {
        NewToken().IsExpired(ExpiresAt.AddSeconds(-1)).Should().BeFalse();
    }

    [Fact]
    public void IsExpired_atExactExpiry_returnsTrue()
    {
        NewToken().IsExpired(ExpiresAt).Should().BeTrue();
    }

    [Fact]
    public void IsExpired_oneSecondAfterExpiry_returnsTrue()
    {
        NewToken().IsExpired(ExpiresAt.AddSeconds(1)).Should().BeTrue();
    }

    // ---------- MarkUsed() ----------

    [Fact]
    public void MarkUsed_firstTime_setsUsedAt()
    {
        var token = NewToken();
        var now = ExpiresAt.AddSeconds(-60);

        token.MarkUsed(now);

        token.UsedAt.Should().Be(now);
        token.IsUsed.Should().BeTrue();
    }

    [Fact]
    public void MarkUsed_twice_throwsInvalidOperationException()
    {
        var token = NewToken();
        token.MarkUsed(ExpiresAt.AddSeconds(-60));

        var act = () => token.MarkUsed(ExpiresAt.AddSeconds(-30));

        act.Should().Throw<InvalidOperationException>().WithMessage("Token zaten kullanılmış");
    }

    // ---------- IsUsable() ----------

    [Fact]
    public void IsUsable_notUsedAndNotExpired_returnsTrue()
    {
        NewToken().IsUsable(ExpiresAt.AddSeconds(-60)).Should().BeTrue();
    }

    [Fact]
    public void IsUsable_afterMarkUsed_returnsFalse()
    {
        var token = NewToken();
        token.MarkUsed(ExpiresAt.AddSeconds(-60));

        token.IsUsable(ExpiresAt.AddSeconds(-30)).Should().BeFalse();
    }

    // ---------- IsIssuedFor() ----------

    [Fact]
    public void IsIssuedFor_sameEmail_returnsTrue()
    {
        NewToken().IsIssuedFor(Email).Should().BeTrue();
    }

    [Fact]
    public void IsIssuedFor_differentEmail_returnsFalse()
    {
        NewToken().IsIssuedFor("aysefff@gmail.com").Should().BeFalse();
    }

    // ---------- C# ek: fabrika zorunlu alanları ve eşitlik (Java: Objects.requireNonNull / equals) ----------

    [Fact]
    public void Issue_withNullEmailOrHash_throwsArgumentNullExceptionWithMessage()
    {
        var noEmail = () => EmailVerificationToken.Issue(1L, null!, "h", ExpiresAt);
        var noHash = () => EmailVerificationToken.Issue(1L, Email, null!, ExpiresAt);

        noEmail.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("email zorunlu");
        noHash.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("tokenHash zorunlu");
    }

    [Fact]
    public void Equality_unsavedEntitiesAreOnlyEqualToThemselves()
    {
        var a = NewToken();
        var b = NewToken();

        a.Equals(a).Should().BeTrue();
        a.Equals(b).Should().BeFalse();
        a.GetHashCode().Should().Be(b.GetHashCode());
    }
}
