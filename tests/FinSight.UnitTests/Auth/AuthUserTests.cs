using FinSight.Modules.Auth.Security;

namespace FinSight.UnitTests.Auth;

// Java AuthUserTest
public class AuthUserTests
{
    // KARAR 4.5-a: doğrulanmamış kullanıcı da login olabilir. AuthUser email doğrulamasına bağlı değil,
    // Spring'in login bayrakları (enabled, locked...) hepsi true. Silinmiş hesap için bu 5.6'da değişecek.
    [Fact]
    public void Flags_allTrue_soUnverifiedUsersCanLogIn()
    {
        var user = new AuthUser(1L, "ayse@example.com", "hash");

        user.IsEnabled.Should().BeTrue();
        user.IsAccountNonLocked.Should().BeTrue();
        user.IsAccountNonExpired.Should().BeTrue();
        user.IsCredentialsNonExpired.Should().BeTrue();
    }

    // Java toString: hash log'a sızmasın (Ders 34)
    [Fact]
    public void ToString_masksThePasswordHash()
    {
        var text = new AuthUser(1L, "ayse@example.com", "$2a$10$secrethash").ToString();

        text.Should().Be("AuthUser[userId=1, email=ayse@example.com, passwordHash=***]");
        text.Should().NotContain("secrethash");
    }
}
