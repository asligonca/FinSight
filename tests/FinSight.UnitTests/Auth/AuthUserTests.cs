using FinSight.Modules.Auth.Security;

namespace FinSight.UnitTests.Auth;

public class AuthUserTests
{
    [Fact]
    public void Flags_allTrue_soUnverifiedUsersCanLogIn()
    {
        var user = new AuthUser(1L, "ayse@example.com", "hash");

        user.IsEnabled.Should().BeTrue();
        user.IsAccountNonLocked.Should().BeTrue();
        user.IsAccountNonExpired.Should().BeTrue();
        user.IsCredentialsNonExpired.Should().BeTrue();
    }

    [Fact]
    public void ToString_masksThePasswordHash()
    {
        var text = new AuthUser(1L, "ayse@example.com", "$2a$10$secrethash").ToString();

        text.Should().Be("AuthUser[userId=1, email=ayse@example.com, passwordHash=***]");
        text.Should().NotContain("secrethash");
    }
}
