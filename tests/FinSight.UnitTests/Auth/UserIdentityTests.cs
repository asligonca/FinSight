using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;

namespace FinSight.UnitTests.Auth;

// Java UserIdentityTest
public class UserIdentityTests
{
    // ---------- Local() ----------

    [Fact]
    public void Local_withValidHash_createsLocalIdentity()
    {
        var identity = UserIdentity.Local(1L, "hash2345");

        identity.Provider.Should().Be(AuthProvider.LOCAL);
        identity.PasswordHash.Should().Be("hash2345");
        identity.ProviderUserId.Should().BeNull();
    }

    [Fact]
    public void Local_withNullHash_throwsArgumentNullException()
    {
        var act = () => UserIdentity.Local(1L, null!);

        act.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("LOCAL kimlik için passwordHash zorunlu");
    }

    // ---------- External() ----------

    [Fact]
    public void External_withGoogle_createsExternalIdentity()
    {
        var identity = UserIdentity.External(1L, AuthProvider.GOOGLE, "google-sub-123");

        identity.Provider.Should().Be(AuthProvider.GOOGLE);
        identity.ProviderUserId.Should().Be("google-sub-123");
        identity.PasswordHash.Should().BeNull();
    }

    [Fact]
    public void External_withLocalProvider_throwsArgumentException()
    {
        var act = () => UserIdentity.External(1L, AuthProvider.LOCAL, "abc");

        act.Should().Throw<ArgumentException>().Which.Message.Should().StartWith("LOCAL kimlik için local() kullanılmalı");
    }

    [Fact]
    public void External_withNullProviderUserId_throwsArgumentNullException()
    {
        var act = () => UserIdentity.External(1L, AuthProvider.GOOGLE, null!);

        act.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("Harici kimlik için providerUserId zorunlu");
    }

    // ---------- ChangePassword() ----------

    [Fact]
    public void ChangePassword_onLocalIdentity_updatesHash()
    {
        var identity = UserIdentity.Local(1L, "eski-hash");

        identity.ChangePassword("yeni-hash");

        identity.PasswordHash.Should().Be("yeni-hash");
    }

    [Fact]
    public void ChangePassword_onExternalIdentity_throwsInvalidOperationException()
    {
        var identity = UserIdentity.External(1L, AuthProvider.GOOGLE, "google-sub-123");

        var act = () => identity.ChangePassword("yeni-hash");

        act.Should().Throw<InvalidOperationException>().WithMessage("Sadece LOCAL kimliğin şifresi olur");
    }

    // ---------- RecordLogin() ----------

    [Fact]
    public void RecordLogin_setsLastLoginAt()
    {
        var identity = UserIdentity.Local(1L, "hash2345");
        var now = DateTimeOffset.Parse("2026-12-05T12:00:00Z");

        identity.RecordLogin(now);

        identity.LastLoginAt.Should().Be(now);
    }

    // ---------- C# ek ----------

    [Fact]
    public void ChangePassword_withNullHash_throwsArgumentNullException()
    {
        var identity = UserIdentity.Local(1L, "eski-hash");

        var act = () => identity.ChangePassword(null!);

        act.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("newPasswordHash zorunlu");
        identity.PasswordHash.Should().Be("eski-hash");
    }
}
