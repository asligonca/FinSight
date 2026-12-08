using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Repositories;
using FinSight.Modules.User.Services;
using FinSight.UnitTests.Support;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Npgsql;
using UserEntity = FinSight.Modules.User.Entities.User;

namespace FinSight.UnitTests.Users;

// Java UserServiceTest (Mockito -> NSubstitute). Java'da @Transactional etkisizdi; burada PassThroughUnitOfWork
public class UserServiceTests
{
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly UserService _userService;

    public UserServiceTests()
    {
        _userService = new UserService(_users, new PassThroughUnitOfWork());
    }

    private static UserEntity NewUser(string? lastName = null) => UserEntity.Create("Ayşe", lastName, "ayse@example.com");

    private void GivenUser(long id, UserEntity? user) => _users.FindByIdAsync(id, Arg.Any<CancellationToken>()).Returns(user);

    [Fact]
    public async Task FindEmailStatus_existingUser_returnsEmailAndVerifiedFlag()
    {
        GivenUser(1, NewUser());

        var result = await _userService.FindEmailStatusAsync(1);

        result.Should().Be(new EmailStatus("ayse@example.com", false));
    }

    [Fact]
    public async Task FindEmailStatus_missingUser_returnsNull()
    {
        GivenUser(1, null);

        (await _userService.FindEmailStatusAsync(1)).Should().BeNull();
    }

    [Fact]
    public async Task FindEmailStatus_carriesPendingEmail()
    {
        var user = NewUser();
        user.RequestEmailChange("yeni@example.com");
        GivenUser(1, user);

        (await _userService.FindEmailStatusAsync(1)).Should().Be(new EmailStatus("ayse@example.com", false, "yeni@example.com"));
    }

    [Fact]
    public async Task MarkEmailVerified_existingUser_setsEmailVerifiedTrue()
    {
        var user = NewUser();
        GivenUser(1, user);

        await _userService.MarkEmailVerifiedAsync(1);

        // save yok: dirty checking, unit of work commit'i UPDATE'i yazar
        user.EmailVerified.Should().BeTrue();
    }

    [Fact]
    public async Task MarkEmailVerified_missingUser_throwsUserNotFound()
    {
        GivenUser(1, null);

        var act = () => _userService.MarkEmailVerifiedAsync(1);

        await act.Should().ThrowAsync<UserNotFoundException>();
    }

    [Fact]
    public async Task FindDeletionRequestedAt_pendingUser_returnsDate()
    {
        var user = NewUser();
        var requestedAt = DateTimeOffset.Parse("2026-12-05T12:00:00Z");
        user.RequestDeletion(requestedAt);
        GivenUser(1, user);

        (await _userService.FindDeletionRequestedAtAsync(1)).Should().Be(requestedAt);
    }

    [Fact]
    public async Task FindDeletionRequestedAt_activeUser_returnsNull()
    {
        GivenUser(1, NewUser());

        (await _userService.FindDeletionRequestedAtAsync(1)).Should().BeNull();
    }

    [Fact]
    public async Task FindDeletionRequestedAt_missingUser_returnsNull()
    {
        GivenUser(1, null);

        (await _userService.FindDeletionRequestedAtAsync(1)).Should().BeNull();
    }

    [Fact]
    public async Task RequestDeletion_existingUser_setsDeletedAt()
    {
        var user = NewUser();
        var now = DateTimeOffset.Parse("2026-12-05T12:00:00Z");
        GivenUser(1, user);

        await _userService.RequestDeletionAsync(1, now);

        user.DeletedAt.Should().Be(now);
    }

    [Fact]
    public async Task RequestDeletion_missingUser_throwsUserNotFound()
    {
        GivenUser(1, null);

        var act = () => _userService.RequestDeletionAsync(1, DateTimeOffset.UtcNow);

        await act.Should().ThrowAsync<UserNotFoundException>();
    }

    [Fact]
    public async Task Restore_pendingUser_clearsDeletedAt()
    {
        var user = NewUser();
        user.RequestDeletion(DateTimeOffset.Parse("2026-12-05T12:00:00Z"));
        GivenUser(1, user);

        await _userService.RestoreAsync(1);

        user.DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task Restore_missingUser_throwsUserNotFound()
    {
        GivenUser(1, null);

        var act = () => _userService.RestoreAsync(1);

        await act.Should().ThrowAsync<UserNotFoundException>();
    }

    [Fact]
    public async Task PurgeDeletedBefore_delegatesToRepositoryAndReturnsCount()
    {
        var cutoff = DateTimeOffset.Parse("2026-12-05T12:00:00Z");
        _users.DeleteByDeletedAtBeforeAsync(cutoff, Arg.Any<CancellationToken>()).Returns(3);

        (await _userService.PurgeDeletedBeforeAsync(cutoff)).Should().Be(3);
        await _users.Received(1).DeleteByDeletedAtBeforeAsync(cutoff, Arg.Any<CancellationToken>());
    }

    // ---------- Email değişikliği ----------

    [Fact]
    public async Task RequestEmailChange_freeEmail_setsNormalizedPendingEmailAndKeepsLoginEmail()
    {
        var user = NewUser();
        GivenUser(1, user);
        _users.ExistsByEmailAsync("yeni@example.com", Arg.Any<CancellationToken>()).Returns(false);

        var result = await _userService.RequestEmailChangeAsync(1, "  Yeni@Example.com ");

        result.Should().Be("yeni@example.com");
        user.PendingEmail.Should().Be("yeni@example.com");
        user.Email.Should().Be("ayse@example.com");
    }

    [Fact]
    public async Task RequestEmailChange_emailTakenByAnyone_throwsAndSetsNothing()
    {
        // kendi mevcut adresi de "dolu" sayılır
        var user = NewUser();
        GivenUser(1, user);
        _users.ExistsByEmailAsync("baskasi@example.com", Arg.Any<CancellationToken>()).Returns(true);

        var act = () => _userService.RequestEmailChangeAsync(1, "baskasi@example.com");

        await act.Should().ThrowAsync<EmailAlreadyExistsException>();
        user.PendingEmail.Should().BeNull();
    }

    [Fact]
    public async Task RequestEmailChange_missingUser_throwsUserNotFound()
    {
        GivenUser(1, null);

        var act = () => _userService.RequestEmailChangeAsync(1, "yeni@example.com");

        await act.Should().ThrowAsync<UserNotFoundException>();
    }

    [Fact]
    public async Task ConfirmPendingEmail_pendingAndFree_movesItToEmailAndReturnsTrue()
    {
        var user = NewUser();
        user.RequestEmailChange("yeni@example.com");
        GivenUser(1, user);
        _users.ExistsByEmailAsync("yeni@example.com", Arg.Any<CancellationToken>()).Returns(false);

        (await _userService.ConfirmPendingEmailAsync(1)).Should().BeTrue();
        user.Email.Should().Be("yeni@example.com");
        user.PendingEmail.Should().BeNull();
    }

    [Fact]
    public async Task ConfirmPendingEmail_takenMeanwhile_returnsFalseAndChangesNothing()
    {
        // doğrulama linki gönderildikten sonra başkası bu adresle kayıt oldu
        var user = NewUser();
        user.RequestEmailChange("yeni@example.com");
        GivenUser(1, user);
        _users.ExistsByEmailAsync("yeni@example.com", Arg.Any<CancellationToken>()).Returns(true);

        (await _userService.ConfirmPendingEmailAsync(1)).Should().BeFalse();
        user.Email.Should().Be("ayse@example.com");
        user.PendingEmail.Should().Be("yeni@example.com");
    }

    [Fact]
    public async Task ConfirmPendingEmail_noPendingEmail_returnsFalse()
    {
        GivenUser(1, NewUser());

        (await _userService.ConfirmPendingEmailAsync(1)).Should().BeFalse();
    }

    // ---------- Profil güncelleme (PATCH) ----------

    private static UserEntity UserWithProfile()
    {
        var user = UserEntity.Create("Ayşe", "Yılmaz", "ayse@example.com");
        user.ChangePhone("+905551234567");
        user.ChangeBirthday(new DateOnly(1995, 4, 20));
        return user;
    }

    [Fact]
    public async Task UpdateProfile_onlyProvidedFieldsChange_othersStayUntouched()
    {
        GivenUser(1, UserWithProfile());
        var update = new ProfileUpdate(new ProfileUpdate.Change<string?>("Fatma"), null, null, null);

        var profile = await _userService.UpdateProfileAsync(1, update);

        profile.FirstName.Should().Be("Fatma");
        profile.LastName.Should().Be("Yılmaz");
        profile.Phone.Should().Be("+905551234567");
        profile.Birthday.Should().Be(new DateOnly(1995, 4, 20));
        await _users.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());   // Java flush()
    }

    [Fact]
    public async Task UpdateProfile_changeWithNullValue_clearsTheField()
    {
        var user = UserWithProfile();
        GivenUser(1, user);
        var update = new ProfileUpdate(null, null, new ProfileUpdate.Change<string?>(null), new ProfileUpdate.Change<DateOnly?>(null));

        await _userService.UpdateProfileAsync(1, update);

        user.Phone.Should().BeNull();
        user.Birthday.Should().BeNull();
        user.FirstName.Should().Be("Ayşe");
    }

    [Fact]
    public async Task UpdateProfile_neverTouchesEmail()
    {
        var user = UserWithProfile();
        GivenUser(1, user);

        await _userService.UpdateProfileAsync(1, new ProfileUpdate(new ProfileUpdate.Change<string?>("Fatma"), null, null, null));

        user.Email.Should().Be("ayse@example.com");
        user.PendingEmail.Should().BeNull();
    }

    [Fact]
    public async Task UpdateProfile_phoneUniqueViolation_throwsPhoneAlreadyExists()
    {
        // uk_users_phone flush'ta patlar
        GivenUser(1, UserWithProfile());
        _users.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(UniqueViolation("uk_users_phone"));
        var update = new ProfileUpdate(null, null, new ProfileUpdate.Change<string?>("+905559999999"), null);

        var act = () => _userService.UpdateProfileAsync(1, update);

        await act.Should().ThrowAsync<PhoneAlreadyExistsException>();
    }

    [Fact]
    public async Task UpdateProfile_otherIntegrityViolation_isNotMaskedAsPhoneConflict()
    {
        GivenUser(1, UserWithProfile());
        _users.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(UniqueViolation("uk_baska_bir_kural"));
        var update = new ProfileUpdate(new ProfileUpdate.Change<string?>("Fatma"), null, null, null);

        var act = () => _userService.UpdateProfileAsync(1, update);

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task UpdateProfile_missingUser_throwsUserNotFound()
    {
        GivenUser(1, null);

        var act = () => _userService.UpdateProfileAsync(1, new ProfileUpdate(null, null, null, null));

        await act.Should().ThrowAsync<UserNotFoundException>();
    }

    private static DbUpdateException UniqueViolation(string constraint)
        => new("unique violation", new PostgresException("duplicate key", "ERROR", "ERROR", "23505", constraintName: constraint));

    // ---------- Java testinde olmayan (yeni) metotlar ----------

    [Fact]
    public async Task CreateUser_normalizesEmailAndSavesNewUser()
    {
        var created = await _userService.CreateUserAsync("Ayşe", "Yılmaz", "  Ayse@Example.COM ");

        created.Email.Should().Be("ayse@example.com");
        _users.Received(1).Add(Arg.Is<UserEntity>(u => u.Email == "ayse@example.com" && u.FirstName == "Ayşe" && u.LastName == "Yılmaz"));
        await _users.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateUser_emailUniqueViolation_throwsEmailAlreadyExistsWithNormalizedEmail()
    {
        _users.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(UniqueViolation("uk_users_email"));

        var act = () => _userService.CreateUserAsync("Ayşe", null, "Ayse@Example.com");

        (await act.Should().ThrowAsync<EmailAlreadyExistsException>()).Which.Message.Should().Be("Bu email zaten kullanılıyor: ayse@example.com");
    }

    [Fact]
    public async Task CreateUser_otherViolation_isRethrownAsIs()
    {
        _users.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(UniqueViolation("uk_users_phone"));

        var act = () => _userService.CreateUserAsync("Ayşe", null, "ayse@example.com");

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task ExistsByEmail_usesNormalizedEmail()
    {
        _users.ExistsByEmailAsync("ayse@example.com", Arg.Any<CancellationToken>()).Returns(true);

        (await _userService.ExistsByEmailAsync(" AYSE@example.com ")).Should().BeTrue();
    }

    [Fact]
    public async Task ExistsByEmail_turkishDottedCapitalI_isLowercasedLikeJava()
    {
        // Java toLowerCase(Locale.ROOT): 'İ' -> "i̇" (i + U+0307); .NET ToLowerInvariant bunu "i" yapardı (karar #2)
        _users.ExistsByEmailAsync("i̇@example.com", Arg.Any<CancellationToken>()).Returns(true);

        (await _userService.ExistsByEmailAsync("İ@example.com")).Should().BeTrue();
    }

    [Fact]
    public async Task FindIdByEmail_usesNormalizedEmailAndReturnsIdOrNull()
    {
        _users.FindByEmailAsync("ayse@example.com", Arg.Any<CancellationToken>()).Returns(NewUser());

        (await _userService.FindIdByEmailAsync(" Ayse@Example.com")).Should().Be(0);   // kaydedilmemiş entity: id henüz atanmadı
        (await _userService.FindIdByEmailAsync("yok@example.com")).Should().BeNull();
    }

    [Fact]
    public async Task GetProfile_existingUser_mapsAllFields()
    {
        var user = UserWithProfile();
        user.RequestEmailChange("yeni@example.com");
        user.VerifyEmail();
        GivenUser(1, user);

        var profile = await _userService.GetProfileAsync(1);

        profile.Should().Be(new UserProfile(0, "Ayşe", "Yılmaz", "ayse@example.com", "yeni@example.com", "+905551234567",
            new DateOnly(1995, 4, 20), true, default));
    }

    [Fact]
    public async Task GetProfile_missingUser_throwsUserNotFound()
    {
        GivenUser(7, null);

        var act = () => _userService.GetProfileAsync(7);

        (await act.Should().ThrowAsync<UserNotFoundException>()).Which.Message.Should().Be("kullanıcı bulunamadı:7");
    }
}
