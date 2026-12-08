using FinSight.IntegrationTests.Support;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.IntegrationTests.Users;

// UserService + gerçek UnitOfWork + gerçek PostgreSQL: Java'da @Transactional/dirty-checking/unique ihlali davranışlarının EF karşılığı
[Collection(DatabaseCollection.Name)]
public class UserServiceIntegrationTests(PostgresTemplateFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, 678, TimeSpan.Zero);

    private static async Task<T> WithServiceAsync<T>(TestHarness harness, Func<IUserService, Task<T>> action)
    {
        await using var scope = harness.CreateScope();   // her çağrı yeni kapsam = yeni DbContext (istek başına)
        return await action(scope.ServiceProvider.GetRequiredService<IUserService>());
    }

    [Fact]
    public async Task CreateUser_normalizesEmailPersistsAndReturnsIdAndEmail()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);

        var created = await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", null, "  Ayse@Example.COM "));

        created.Id.Should().BeGreaterThan(0);
        created.Email.Should().Be("ayse@example.com");
        (await db.ScalarAsync<string>("SELECT email FROM users WHERE id = @id", ("id", created.Id))).Should().Be("ayse@example.com");
        (await WithServiceAsync(harness, s => s.ExistsByEmailAsync("AYSE@example.com"))).Should().BeTrue();
        (await WithServiceAsync(harness, s => s.FindIdByEmailAsync(" ayse@EXAMPLE.com"))).Should().Be(created.Id);
        (await WithServiceAsync(harness, s => s.FindIdByEmailAsync("yok@example.com"))).Should().BeNull();
    }

    [Fact]
    public async Task CreateUser_duplicateEmail_throwsEmailAlreadyExistsAndLeavesFirstUserIntact()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db);
        await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", null, "ayse@example.com"));

        var act = () => WithServiceAsync(harness, s => s.CreateUserAsync("Başka", null, "AYSE@example.com"));

        (await act.Should().ThrowAsync<EmailAlreadyExistsException>()).Which.Message.Should().Be("Bu email zaten kullanılıyor: ayse@example.com");
        (await db.ScalarAsync<long>("SELECT count(*) FROM users")).Should().Be(1);
    }

    [Fact]
    public async Task GetProfile_returnsStoredValues_andMissingUserThrows()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = (await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", "Yılmaz", "ayse@example.com"))).Id;

        var profile = await WithServiceAsync(harness, s => s.GetProfileAsync(id));

        profile.Should().Be(new UserProfile(id, "Ayşe", "Yılmaz", "ayse@example.com", null, null, null, false, Now));
        var act = () => WithServiceAsync(harness, s => s.GetProfileAsync(id + 1000));
        await act.Should().ThrowAsync<UserNotFoundException>();
    }

    [Fact]
    public async Task UpdateProfile_persistsOnlyProvidedFields_andBumpsUpdatedAt()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = (await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", "Yılmaz", "ayse@example.com"))).Id;
        harness.Clock.Advance(TimeSpan.FromHours(1));

        var profile = await WithServiceAsync(harness, s => s.UpdateProfileAsync(id, new ProfileUpdate(
            new ProfileUpdate.Change<string?>("Fatma"), new ProfileUpdate.Change<string?>(null),
            new ProfileUpdate.Change<string?>("+905551234567"), new ProfileUpdate.Change<DateOnly?>(new DateOnly(1995, 4, 20)))));

        profile.FirstName.Should().Be("Fatma");
        profile.LastName.Should().BeNull();
        profile.Phone.Should().Be("+905551234567");
        profile.Birthday.Should().Be(new DateOnly(1995, 4, 20));
        profile.Email.Should().Be("ayse@example.com");
        (await db.ScalarAsync<DateTimeOffset>("SELECT updated_at FROM users WHERE id = @id", ("id", id))).Should().Be(Now.AddHours(1));
        (await db.ScalarAsync<DateTimeOffset>("SELECT created_at FROM users WHERE id = @id", ("id", id))).Should().Be(Now);

        // Telefonu temizle (Change(null)), diğer alanlara dokunma
        await WithServiceAsync(harness, s => s.UpdateProfileAsync(id, new ProfileUpdate(null, null, new ProfileUpdate.Change<string?>(null), null)));
        (await db.ScalarAsync<string>("SELECT phone FROM users WHERE id = @id", ("id", id))).Should().BeNull();
        (await db.ScalarAsync<string>("SELECT first_name FROM users WHERE id = @id", ("id", id))).Should().Be("Fatma");
    }

    [Fact]
    public async Task UpdateProfile_phoneOwnedByAnotherUser_throwsPhoneAlreadyExistsAndRollsBack()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        await UserTestSupport.InsertUserAsync(db, "baska@example.com", phone: "+905551234567");
        var id = (await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", null, "ayse@example.com"))).Id;

        var act = () => WithServiceAsync(harness, s => s.UpdateProfileAsync(id, new ProfileUpdate(
            new ProfileUpdate.Change<string?>("Fatma"), null, new ProfileUpdate.Change<string?>("+905551234567"), null)));

        await act.Should().ThrowAsync<PhoneAlreadyExistsException>();
        // aynı istekteki firstName değişikliği de geri alınır
        (await db.ScalarAsync<string>("SELECT first_name FROM users WHERE id = @id", ("id", id))).Should().Be("Ayşe");
    }

    [Fact]
    public async Task UpdateProfile_ownPhoneAgain_isNotAConflict()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = await UserTestSupport.InsertUserAsync(db, "ayse@example.com", phone: "+905551234567");

        var profile = await WithServiceAsync(harness, s => s.UpdateProfileAsync(id, new ProfileUpdate(null, null, new ProfileUpdate.Change<string?>("+905551234567"), null)));

        profile.Phone.Should().Be("+905551234567");
    }

    [Fact]
    public async Task EmailChange_requestThenConfirm_movesPendingEmailToLoginEmail()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = (await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", null, "ayse@example.com"))).Id;

        var normalized = await WithServiceAsync(harness, s => s.RequestEmailChangeAsync(id, "  Yeni@Example.com "));

        normalized.Should().Be("yeni@example.com");
        (await WithServiceAsync(harness, s => s.FindEmailStatusAsync(id))).Should().Be(new EmailStatus("ayse@example.com", false, "yeni@example.com"));

        (await WithServiceAsync(harness, s => s.ConfirmPendingEmailAsync(id))).Should().BeTrue();

        (await WithServiceAsync(harness, s => s.FindEmailStatusAsync(id))).Should().Be(new EmailStatus("yeni@example.com", true, null));
        (await WithServiceAsync(harness, s => s.ConfirmPendingEmailAsync(id))).Should().BeFalse();   // bekleyen adres kalmadı
    }

    [Fact]
    public async Task EmailChange_toAnAddressInUse_isRejected_andConfirmFailsWhenTakenMeanwhile()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = (await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", null, "ayse@example.com"))).Id;
        await WithServiceAsync(harness, s => s.CreateUserAsync("Mehmet", null, "mehmet@example.com"));

        var taken = () => WithServiceAsync(harness, s => s.RequestEmailChangeAsync(id, "MEHMET@example.com"));
        await taken.Should().ThrowAsync<EmailAlreadyExistsException>();

        await WithServiceAsync(harness, s => s.RequestEmailChangeAsync(id, "yeni@example.com"));
        await WithServiceAsync(harness, s => s.CreateUserAsync("Üçüncü", null, "yeni@example.com"));   // bu arada başkası aldı

        (await WithServiceAsync(harness, s => s.ConfirmPendingEmailAsync(id))).Should().BeFalse();
        (await WithServiceAsync(harness, s => s.FindEmailStatusAsync(id))).Should().Be(new EmailStatus("ayse@example.com", false, "yeni@example.com"));
    }

    [Fact]
    public async Task MarkEmailVerified_persistsViaDirtyChecking()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = (await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", null, "ayse@example.com"))).Id;

        await WithServiceAsync(harness, async s =>
        {
            await s.MarkEmailVerifiedAsync(id);
            return 0;
        });

        (await db.ScalarAsync<bool>("SELECT email_verified FROM users WHERE id = @id", ("id", id))).Should().BeTrue();
    }

    [Fact]
    public async Task Deletion_requestKeepsFirstDate_restoreClears_missingUserThrows()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = (await WithServiceAsync(harness, s => s.CreateUserAsync("Ayşe", null, "ayse@example.com"))).Id;
        var dec5 = DateTimeOffset.Parse("2026-12-05T12:00:00Z");

        (await WithServiceAsync(harness, s => s.FindDeletionRequestedAtAsync(id))).Should().BeNull();
        await WithServiceAsync(harness, async s => { await s.RequestDeletionAsync(id, dec5); return 0; });
        await WithServiceAsync(harness, async s => { await s.RequestDeletionAsync(id, dec5.AddDays(15)); return 0; });
        (await WithServiceAsync(harness, s => s.FindDeletionRequestedAtAsync(id))).Should().Be(dec5);

        await WithServiceAsync(harness, async s => { await s.RestoreAsync(id); return 0; });
        (await WithServiceAsync(harness, s => s.FindDeletionRequestedAtAsync(id))).Should().BeNull();

        var missing = () => WithServiceAsync(harness, async s => { await s.RequestDeletionAsync(id + 1000, dec5); return 0; });
        await missing.Should().ThrowAsync<UserNotFoundException>();
    }

    [Fact]
    public async Task PurgeDeletedBefore_deletesExpiredAccountsAndReturnsCount()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        await UserTestSupport.InsertUserAsync(db, "old@example.com", deletedAt: DateTimeOffset.Parse("2026-11-01T00:00:00Z"));
        await UserTestSupport.InsertUserAsync(db, "new@example.com", deletedAt: DateTimeOffset.Parse("2026-12-20T00:00:00Z"));
        await UserTestSupport.InsertUserAsync(db, "active@example.com");

        var purged = await WithServiceAsync(harness, s => s.PurgeDeletedBeforeAsync(DateTimeOffset.Parse("2026-12-11T03:00:00Z")));

        purged.Should().Be(1);
        (await db.StringsAsync("SELECT email FROM users ORDER BY email")).Should().Equal("active@example.com", "new@example.com");
    }

    [Fact]
    public async Task DatabaseUserWithTurkishCharacters_roundTripsUnchanged()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = UserTestSupport.CreateHarness(db, Now);
        var id = (await WithServiceAsync(harness, s => s.CreateUserAsync("İsmail Çağrı", "Öztürk Ğ", "ismail@example.com"))).Id;

        var profile = await WithServiceAsync(harness, s => s.GetProfileAsync(id));

        profile.FirstName.Should().Be("İsmail Çağrı");
        profile.LastName.Should().Be("Öztürk Ğ");
    }
}
