using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.Modules.User.Repositories;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;
using static FinSight.IntegrationTests.Auth.AuthTestSupport;

namespace FinSight.IntegrationTests.Auth;

// EmailVerificationService + gerçek UnitOfWork + gerçek PostgreSQL: doğrulama, bekleme süresi, resend yarışı (#4), adres yarışı (#5)
[Collection(DatabaseCollection.Name)]
public class EmailVerificationServiceIntegrationTests(PostgresTemplateFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static Task<T> Service<T>(TestHarness harness, Func<IEmailVerificationService, Task<T>> action)
        => WithScopeAsync(harness, sp => action(sp.GetRequiredService<IEmailVerificationService>()));

    private static Task<string> Issue(TestHarness harness, long userId, string email)
        => Service(harness, s => s.IssueTokenAsync(userId, email));

    [Fact]
    public async Task IssueToken_storesOnlyTheHash_replacesThePreviousUnusedToken_andVerifyConsumesIt()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "ayse@example.com");

        var raw1 = await Issue(harness, userId, "ayse@example.com");
        var raw2 = await Issue(harness, userId, "ayse@example.com");

        raw1.Should().NotBe(raw2);
        (await db.StringsAsync("SELECT token_hash FROM email_verification_tokens")).Should().Equal(
            harness.CreateScope().ServiceProvider.GetRequiredService<IVerificationTokenGenerator>().Hash(raw2));
        (await db.ScalarAsync<DateTimeOffset>("SELECT expires_at FROM email_verification_tokens")).Should().Be(Now.AddHours(24));

        (await Service(harness, s => s.VerifyAsync(raw1))).Should().Be(EmailVerificationResult.INVALID);   // silinmiş eski token
        (await Service(harness, s => s.VerifyAsync(raw2))).Should().Be(EmailVerificationResult.VERIFIED);
        (await db.ScalarAsync<bool>("SELECT email_verified FROM users WHERE id = @id", ("id", userId))).Should().BeTrue();
        (await db.ScalarAsync<DateTimeOffset>("SELECT used_at FROM email_verification_tokens")).Should().Be(Now);
        (await Service(harness, s => s.VerifyAsync(raw2))).Should().Be(EmailVerificationResult.INVALID);   // tek kullanımlık
    }

    [Fact]
    public async Task Verify_expiredToken_isInvalidAndUserStaysUnverified()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "ayse@example.com");
        var raw = await Issue(harness, userId, "ayse@example.com");

        harness.Clock.Advance(TimeSpan.FromHours(24));   // now >= expiresAt

        (await Service(harness, s => s.VerifyAsync(raw))).Should().Be(EmailVerificationResult.INVALID);
        (await db.ScalarAsync<bool>("SELECT email_verified FROM users WHERE id = @id", ("id", userId))).Should().BeFalse();
    }

    [Fact]
    public async Task Resend_respectsCooldownWithRetryAfter_thenAllowsAgainAndRaisesEventsAfterCommit()
    {
        var verificationEvents = new EventCollector<VerificationEmailRequested>();
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now, services => services.AddSingleton<IAfterCommitHandler<VerificationEmailRequested>>(verificationEvents));
        var userId = await InsertUserAsync(db, "ayse@example.com");

        (await Service(harness, s => s.ResendAsync(userId))).Should().Be(ResendResult.SENT);
        verificationEvents.Events.Should().ContainSingle().Which.Purpose.Should().Be(VerificationPurpose.REGISTRATION);

        harness.Clock.Advance(TimeSpan.FromSeconds(30));
        var tooSoon = () => Service(harness, s => s.ResendAsync(userId));
        (await tooSoon.Should().ThrowAsync<VerificationResendTooSoonException>()).Which.RetryAfterSeconds.Should().Be(30);
        verificationEvents.Events.Should().HaveCount(1);   // reddedilen istek mail olayı üretmedi

        harness.Clock.Advance(TimeSpan.FromSeconds(30));   // tam 60 sn: izinli
        (await Service(harness, s => s.ResendAsync(userId))).Should().Be(ResendResult.SENT);
        verificationEvents.Events.Should().HaveCount(2);
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens")).Should().Be(1);

        await db.ExecuteAsync("UPDATE users SET email_verified = TRUE");
        (await Service(harness, s => s.ResendAsync(userId))).Should().Be(ResendResult.ALREADY_VERIFIED);
    }

    [Fact]
    public async Task Resend_twoConcurrentRequests_oneIsSentTheOtherGets429NotAServerError()
    {
        // Java hatası #4: kilitsiz iki istek bekleme kontrolünü birlikte geçip partial unique index'e çarpardı (500)
        await using var db = await fixture.CreateDatabaseAsync();
        var barrier = new AsyncBarrier(2);
        await using var harness = CreateHarness(db, Now, services => services.AddScoped<IEmailVerificationTokenRepository>(sp =>
            new BarrierVerificationTokenRepository(ActivatorUtilities.CreateInstance<EmailVerificationTokenRepository>(sp), barrier, beforeLock: true)));
        var userId = await InsertUserAsync(db, "ayse@example.com");

        var outcomes = await Task.WhenAll(
            Task.Run(() => Attempt(harness, userId)),
            Task.Run(() => Attempt(harness, userId)));

        outcomes.Count(o => o == "SENT").Should().Be(1);
        outcomes.Count(o => o == "TOO_SOON").Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens")).Should().Be(1);
    }

    private static async Task<string> Attempt(TestHarness harness, long userId)
    {
        try
        {
            return (await Service(harness, s => s.ResendAsync(userId))).ToString();
        }
        catch (VerificationResendTooSoonException)
        {
            return "TOO_SOON";
        }
    }

    [Fact]
    public async Task IssueToken_concurrentInsertsThatSlipPastTheLock_areTranslatedToTooSoon()
    {
        // Son savunma: kilit kullanmayan iki IssueToken (silme sonrası buluşturulur) -> ikincisi partial unique index'e çarpar -> 429
        await using var db = await fixture.CreateDatabaseAsync();
        var barrier = new AsyncBarrier(2);
        await using var harness = CreateHarness(db, Now, services => services.AddScoped<IEmailVerificationTokenRepository>(sp =>
            new BarrierVerificationTokenRepository(ActivatorUtilities.CreateInstance<EmailVerificationTokenRepository>(sp), barrier, beforeLock: false)));
        var userId = await InsertUserAsync(db, "ayse@example.com");

        var outcomes = await Task.WhenAll(
            Task.Run(() => TryIssue(harness, userId)),
            Task.Run(() => TryIssue(harness, userId)));

        outcomes.Should().BeEquivalentTo(["ISSUED", "TOO_SOON"]);
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens")).Should().Be(1);
    }

    private static async Task<string> TryIssue(TestHarness harness, long userId)
    {
        try
        {
            await Issue(harness, userId, "ayse@example.com");
            return "ISSUED";
        }
        catch (VerificationResendTooSoonException e)
        {
            e.RetryAfterSeconds.Should().Be(60);
            return "TOO_SOON";
        }
    }

    [Fact]
    public async Task EmailChange_verifyMovesPendingAddressToLoginEmail_andKeepsPurposeSeparation()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "eski@example.com", verified: true);
        await WithScopeAsync(harness, sp => sp.GetRequiredService<IUserService>().RequestEmailChangeAsync(userId, "Yeni@Example.com"));
        var raw = await Issue(harness, userId, "yeni@example.com");

        (await Service(harness, s => s.VerifyAsync(raw))).Should().Be(EmailVerificationResult.VERIFIED);

        (await db.StringsAsync("SELECT email || '|' || COALESCE(pending_email, '-') FROM users")).Should().Equal("yeni@example.com|-");
        (await db.ScalarAsync<DateTimeOffset>("SELECT used_at FROM email_verification_tokens")).Should().Be(Now);
    }

    [Fact]
    public async Task EmailChange_addressTakenBeforeClick_isInvalidAndTokenStaysUnused()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "eski@example.com", verified: true);
        await WithScopeAsync(harness, sp => sp.GetRequiredService<IUserService>().RequestEmailChangeAsync(userId, "yeni@example.com"));
        var raw = await Issue(harness, userId, "yeni@example.com");
        await InsertUserAsync(db, "yeni@example.com");   // bu arada başkası aldı

        (await Service(harness, s => s.VerifyAsync(raw))).Should().Be(EmailVerificationResult.INVALID);

        (await db.ScalarAsync<DateTimeOffset?>("SELECT used_at FROM email_verification_tokens")).Should().BeNull();
        (await db.StringsAsync($"SELECT email FROM users WHERE id = {userId}")).Should().Equal("eski@example.com");
    }

    [Fact]
    public async Task EmailChange_addressTakenBetweenCheckAndCommit_isInvalidInsteadOfServerError()
    {
        // Java hatası #5: "adres boş mu" bakışı ile commit arasında başkası adresi alır -> uk_users_email 23505 (Java'da 500)
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now, services => services.AddScoped<IUserService>(sp =>
            new RacingUserService(ActivatorUtilities.CreateInstance<UserService>(sp),
                () => db.ExecuteAsync("INSERT INTO users (first_name, email) VALUES ('Yarışçı', 'yeni@example.com')"))));
        var userId = await InsertUserAsync(db, "eski@example.com", verified: true);
        await WithScopeAsync(harness, sp => sp.GetRequiredService<IUserService>().RequestEmailChangeAsync(userId, "yeni@example.com"));
        var raw = await Issue(harness, userId, "yeni@example.com");

        (await Service(harness, s => s.VerifyAsync(raw))).Should().Be(EmailVerificationResult.INVALID);

        // tüm transaction geri alındı: kullanıcı değişmedi, token harcanmadı, bekleyen adres duruyor
        (await db.ScalarAsync<DateTimeOffset?>("SELECT used_at FROM email_verification_tokens")).Should().BeNull();
        (await db.StringsAsync($"SELECT email || '|' || pending_email FROM users WHERE id = {userId}")).Should().Equal("eski@example.com|yeni@example.com");
    }

    [Fact]
    public async Task Verify_racingWithResend_isInvalidInsteadOfServerError_andRollsBack()
    {
        // Opus K9#2: Verify token'ı okur; araya giren resend token'ı silip yenisini yazar -> Verify'ın "used_at" UPDATE'i 0 satır
        // etkiler (DbUpdateConcurrencyException, eskiden 500). Kullanıcı kilidi sayesinde token kilitten sonra yeniden okunur
        await using var db = await fixture.CreateDatabaseAsync();
        TestHarness? harnessRef = null;
        long userId = 0;
        await using var harness = CreateHarness(db, Now, services => services.AddScoped<IEmailVerificationTokenRepository>(sp =>
            new HookedVerificationTokenRepository(ActivatorUtilities.CreateInstance<EmailVerificationTokenRepository>(sp), async () =>
            {
                harnessRef!.Clock.Advance(Cooldown + TimeSpan.FromSeconds(1));
                await Service(harnessRef, s => s.ResendAsync(userId));
            })));
        harnessRef = harness;
        userId = await InsertUserAsync(db, "ayse@example.com");
        var raw = await Issue(harness, userId, "ayse@example.com");

        (await Service(harness, s => s.VerifyAsync(raw))).Should().Be(EmailVerificationResult.INVALID);

        (await db.ScalarAsync<bool>("SELECT email_verified FROM users")).Should().BeFalse();
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens WHERE used_at IS NULL")).Should().Be(1);   // resend'in yeni token'ı duruyor
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens WHERE used_at IS NOT NULL")).Should().Be(0);
    }

    [Fact]
    public async Task Verify_waitsForTheUsersVerificationLock()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = CreateHarness(db, Now);
        var userId = await InsertUserAsync(db, "ayse@example.com");
        var raw = await Issue(harness, userId, "ayse@example.com");

        await using var holder = await db.OpenAsync();
        await using var tx = await holder.BeginTransactionAsync();
        await using (var cmd = new Npgsql.NpgsqlCommand("SELECT pg_advisory_xact_lock(@id)", holder, tx))
        {
            cmd.Parameters.AddWithValue("id", userId);
            await cmd.ExecuteNonQueryAsync();
        }

        var pending = Task.Run(() => Service(harness, s => s.VerifyAsync(raw)));
        (await Task.WhenAny(pending, Task.Delay(TimeSpan.FromMilliseconds(800)))).Should().NotBe(pending, "verify doğrulama kilidini beklemeli");
        await tx.CommitAsync();
        (await pending.WaitAsync(TimeSpan.FromSeconds(10))).Should().Be(EmailVerificationResult.VERIFIED);
    }
}
