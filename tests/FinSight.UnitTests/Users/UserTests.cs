using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.UnitTests.Users;

// Java UserTest
public class UserTests
{
    private static UserEntity NewUser() => UserEntity.Create("Ayse", "Yilmaz", "ayse@example.com");

    [Fact]
    public void Create_newUser_startsWithUnverifiedEmail()
    {
        var user = UserEntity.Create("Ayse", "Yilmaz", "ayse@example.com");

        user.EmailVerified.Should().BeFalse();
    }

    [Fact]
    public void Create_withNullFirstName_throwsArgumentNullExceptionWithMessage()
    {
        var act = () => UserEntity.Create(null!, "Yilmaz", "ayse@example.com");

        // Java NullPointerException("isim boş olamaz"): .NET karşılığı ArgumentNullException; mesaj aynen taşınır
        var exception = act.Should().Throw<ArgumentNullException>().Which;
        exception.Message.Should().StartWith("isim boş olamaz");
        exception.ParamName.Should().Be("firstName");
    }

    [Fact]
    public void Create_withNullEmail_throwsArgumentNullExceptionWithMessage()
    {
        var act = () => UserEntity.Create("Ayse", null, null!);

        act.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("email boş olamaz");
    }

    [Fact]
    public void VerifyEmail_setsEmailVerifiedToTrue()
    {
        var user = NewUser();

        user.VerifyEmail();

        user.EmailVerified.Should().BeTrue();
    }

    [Fact]
    public void RequestEmailChange_setsPendingEmailAndKeepsLoginEmailAndVerification()
    {
        var user = NewUser();
        user.VerifyEmail();

        user.RequestEmailChange("ayse.yeni@example.com");

        // giriş adresi ve doğrulanmışlık DEĞİŞMEZ (yanlış adres hesabı kilitlemesin)
        user.PendingEmail.Should().Be("ayse.yeni@example.com");
        user.Email.Should().Be("ayse@example.com");
        user.EmailVerified.Should().BeTrue();
    }

    [Fact]
    public void RequestEmailChange_withCurrentEmail_throwsArgumentException()
    {
        var user = NewUser();

        var act = () => user.RequestEmailChange("ayse@example.com");

        act.Should().Throw<ArgumentException>();
        user.PendingEmail.Should().BeNull();
    }

    [Fact]
    public void RequestEmailChange_withNull_throwsArgumentNullExceptionWithMessage()
    {
        var act = () => NewUser().RequestEmailChange(null!);

        act.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("newEmail zorunlu");
    }

    [Fact]
    public void ConfirmPendingEmail_movesPendingToEmailAndMarksVerified()
    {
        var user = NewUser();
        user.RequestEmailChange("ayse.yeni@example.com");

        user.ConfirmPendingEmail();

        user.Email.Should().Be("ayse.yeni@example.com");
        user.PendingEmail.Should().BeNull();
        user.EmailVerified.Should().BeTrue();
    }

    [Fact]
    public void ConfirmPendingEmail_withoutPendingEmail_throwsInvalidOperation()
    {
        var user = NewUser();

        var act = user.ConfirmPendingEmail;

        act.Should().Throw<InvalidOperationException>();
        user.Email.Should().Be("ayse@example.com");
    }

    [Fact]
    public void RequestDeletion_firstTime_setsDeletedAt()
    {
        var user = NewUser();
        var dec5 = DateTimeOffset.Parse("2026-12-05T12:00:00Z");

        user.RequestDeletion(dec5);

        user.DeletedAt.Should().Be(dec5);
    }

    [Fact]
    public void RequestDeletion_secondTime_keepsFirstDate()
    {
        var user = NewUser();
        var dec5 = DateTimeOffset.Parse("2026-12-05T12:00:00Z");
        var dec20 = DateTimeOffset.Parse("2026-12-20T12:00:00Z");
        user.RequestDeletion(dec5);

        user.RequestDeletion(dec20);

        user.DeletedAt.Should().Be(dec5);
    }

    [Fact]
    public void RequestDeletion_storesTheInstantInUtc()
    {
        var user = NewUser();

        user.RequestDeletion(new DateTimeOffset(2026, 12, 5, 15, 0, 0, TimeSpan.FromHours(3)));

        // timestamptz'e yalnız UTC ofsetli değer yazılabilir
        user.DeletedAt!.Value.Offset.Should().Be(TimeSpan.Zero);
        user.DeletedAt.Should().Be(DateTimeOffset.Parse("2026-12-05T12:00:00Z"));
    }

    [Fact]
    public void Restore_pendingDeletion_clearsDeletedAt()
    {
        var user = NewUser();
        user.RequestDeletion(DateTimeOffset.Parse("2026-12-05T12:00:00Z"));

        user.Restore();

        user.DeletedAt.Should().BeNull();
    }

    [Fact]
    public void Restore_activeAccount_changesNothing()
    {
        var user = NewUser();

        user.Restore();

        user.DeletedAt.Should().BeNull();
    }

    [Fact]
    public void ProfileChanges_updateOnlyTheirOwnField()
    {
        var user = NewUser();

        user.ChangeFirstName("Fatma");
        user.ChangeLastName(null);
        user.ChangePhone("+905551234567");
        user.ChangeBirthday(new DateOnly(1995, 4, 20));

        user.FirstName.Should().Be("Fatma");
        user.LastName.Should().BeNull();
        user.Phone.Should().Be("+905551234567");
        user.Birthday.Should().Be(new DateOnly(1995, 4, 20));
        user.Email.Should().Be("ayse@example.com");
    }

    [Fact]
    public void ChangeFirstName_withNull_throwsArgumentNullException()
    {
        var act = () => NewUser().ChangeFirstName(null!);

        act.Should().Throw<ArgumentNullException>().Which.Message.Should().StartWith("isim boş olamaz");
    }

    [Fact]
    public void Equals_unsavedUsers_areEqualOnlyToThemselves()
    {
        var first = NewUser();
        var second = NewUser();

        first.Equals(first).Should().BeTrue();
        first.Equals(second).Should().BeFalse();
        first.GetHashCode().Should().Be(second.GetHashCode());   // hashCode sabit: hiç değişmez
    }
}
