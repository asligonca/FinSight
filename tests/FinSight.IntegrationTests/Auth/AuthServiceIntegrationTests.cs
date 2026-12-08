using FinSight.IntegrationTests.Support;
using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using static FinSight.IntegrationTests.Auth.AuthTestSupport;

namespace FinSight.IntegrationTests.Auth;

// AuthService / GoogleAuthService uçtan uca (gerçek UnitOfWork, olay dağıtıcı, PostgreSQL; JWT ve Google sahte)
[Collection(DatabaseCollection.Name)]
public class AuthServiceIntegrationTests(PostgresTemplateFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private const string Password = "cok-uzun-bir-sifre-123";

    private readonly EventCollector<VerificationEmailRequested> _verification = new();
    private readonly EventCollector<EmailChangeNoticeRequested> _notices = new();

    private TestHarness Harness(TestDatabase db, Action<IServiceCollection>? configure = null)
        => CreateHarness(db, Now, services =>
        {
            services.AddSingleton<IAfterCommitHandler<VerificationEmailRequested>>(_verification);
            services.AddSingleton<IAfterCommitHandler<EmailChangeNoticeRequested>>(_notices);
            configure?.Invoke(services);
        });

    private static Task<T> Auth<T>(TestHarness harness, Func<IAuthService, Task<T>> action)
        => WithScopeAsync(harness, sp => action(sp.GetRequiredService<IAuthService>()));

    private static Task Auth(TestHarness harness, Func<IAuthService, Task> action)
        => WithScopeAsync(harness, sp => action(sp.GetRequiredService<IAuthService>()));

    // Yanıt gövdesi id taşımaz (e-posta sızıntısını önlemek için), testler id'yi kullanıcı servisinden okur
    private sealed record Registered(long Id, string Email);

    private static Task<RegisterResponse> RegisterRaw(TestHarness harness, string email = "Ayse@Example.com")
        => Auth(harness, s => s.RegisterAsync(new RegisterRequest("Ayşe", "Yılmaz", email, Password)));

    private static async Task<Registered> Register(TestHarness harness, string email = "Ayse@Example.com")
    {
        var response = await RegisterRaw(harness, email);
        var id = await WithScopeAsync(harness, sp => sp.GetRequiredService<IUserService>().FindIdByEmailAsync(response.Email));
        return new Registered(id!.Value, response.Email);
    }

    [Fact]
    public async Task Register_createsUserIdentityAndToken_andRaisesTheMailEventOnlyAfterCommit()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);

        var response = await Register(harness);

        response.Email.Should().Be("ayse@example.com");
        (await db.StringsAsync("SELECT provider FROM user_identities")).Should().Equal("LOCAL");
        (await db.ScalarAsync<string>("SELECT password_hash FROM user_identities")).Should().StartWith("$2a$10$");
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens")).Should().Be(1);
        var raised = _verification.Events.Should().ContainSingle().Subject;
        raised.UserId.Should().Be(response.Id);
        raised.Purpose.Should().Be(VerificationPurpose.REGISTRATION);
        raised.Email.Should().Be("ayse@example.com");
    }

    [Fact]
    public async Task Register_duplicateEmail_returnsTheSameResponseSilently_withNoEventOrRows()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var first = await RegisterRaw(harness);
        _verification.Events.Should().HaveCount(1);
        var hash = await db.ScalarAsync<string>("SELECT password_hash FROM user_identities");

        var second = await RegisterRaw(harness, "AYSE@example.com");

        second.Should().Be(first);
        _verification.Events.Should().HaveCount(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM users")).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM user_identities")).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM email_verification_tokens")).Should().Be(1);
        (await db.ScalarAsync<string>("SELECT password_hash FROM user_identities")).Should().Be(hash);
    }

    [Fact]
    public async Task Register_concurrentSameEmail_bothGet201Shape_neverThrow_andExactlyOneUserIsCreated()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);

        // Kapı: iki istek de "e-posta yok" görüp INSERT'e gelsin ki uk_users_email (23505) yarışı gerçekten tetiklensin
        using var gate = new Barrier(2);
        var tasks = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            try { gate.SignalAndWait(TimeSpan.FromSeconds(5)); } catch (BarrierPostPhaseException) { }
            return await RegisterRaw(harness);
        })).ToArray();

        var responses = await Task.WhenAll(tasks);

        responses.Should().AllSatisfy(r => r.Should().Be(new RegisterResponse("ayse@example.com")));
        (await db.ScalarAsync<long>("SELECT count(*) FROM users")).Should().Be(1);
        (await db.ScalarAsync<long>("SELECT count(*) FROM user_identities")).Should().Be(1);
        _verification.Events.Should().HaveCount(1);
    }

    [Fact]
    public async Task Login_unverifiedUserGetsSession_wrongPasswordUnknownEmailAndGoogleOnlyAllLookAlike()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness);
        await InsertGoogleOnlyUserAsync(db, "google-only@example.com", "sub-g");

        var session = await Auth(harness, s => s.LoginAsync(new LoginRequest("  AYSE@example.com ", Password)));

        session.AccessToken.Should().Be($"access-{registered.Id}-False");   // doğrulanmamış kullanıcı da girer
        session.ExpiresIn.Should().Be(300);
        session.RefreshToken.ExpiresAt.Should().Be(Now + RefreshTtl);
        (await db.ScalarAsync<DateTimeOffset>("SELECT last_login_at FROM user_identities WHERE provider = 'LOCAL'")).Should().Be(Now);
        (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens")).Should().Be(1);

        foreach (var (email, password) in new[] { ("ayse@example.com", "yanlis-sifre-123456"), ("yok@example.com", Password), ("google-only@example.com", Password) })
        {
            var act = () => Auth(harness, s => s.LoginAsync(new LoginRequest(email, password)));
            await act.Should().ThrowAsync<BadCredentialsException>();
        }
    }

    [Fact]
    public async Task Login_pendingDeletion_isRevealedOnlyWithTheRightPassword_andRestoreReopensTheAccount()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness);
        await Auth(harness, s => s.RequestAccountDeletionAsync(registered.Id, new ConfirmPasswordRequest(Password, null)));

        var wrong = () => Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", "yanlis-sifre-123456")));
        await wrong.Should().ThrowAsync<BadCredentialsException>();
        var pending = () => Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", Password)));
        (await pending.Should().ThrowAsync<AccountPendingDeletionException>()).Which.PurgeAt.Should().Be(Now.AddDays(30));

        await Auth(harness, s => s.RestoreAccountAsync(new LoginRequest("ayse@example.com", Password)));
        (await Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", Password)))).Should().NotBeNull();

        // süre dolmuş ama purge çalışmamış: yanlış şifreyle aynı cevap
        await Auth(harness, s => s.RequestAccountDeletionAsync(registered.Id, new ConfirmPasswordRequest(Password, null)));
        harness.Clock.Advance(TimeSpan.FromDays(30));
        var gone = () => Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", Password)));
        await gone.Should().ThrowAsync<BadCredentialsException>();
    }

    [Fact]
    public async Task Refresh_logout_logoutAll_andChangePassword_revokeSessionsAsDocumented()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness);
        var s1 = await Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", Password)));
        var s2 = await Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", Password)));

        var refreshed = await Auth(harness, s => s.RefreshAsync(s1.RefreshToken.RawToken).SessionAsync());
        refreshed.Should().NotBeNull();
        (await Auth(harness, s => s.RefreshAsync(s1.RefreshToken.RawToken).SessionAsync())).Should().BeNull();   // reuse
        (await Auth(harness, s => s.RefreshAsync(refreshed!.RefreshToken.RawToken).SessionAsync())).Should().BeNull();   // aile iptal

        await Auth(harness, async s => { await s.LogoutAsync(s2.RefreshToken.RawToken); return 0; });
        (await Auth(harness, s => s.RefreshAsync(s2.RefreshToken.RawToken).SessionAsync())).Should().BeNull();

        var s3 = await Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", Password)));
        await Auth(harness, async s => { await s.ChangePasswordAsync(registered.Id, new ChangePasswordRequest(Password, null, "yeni-cok-uzun-sifre-456")); return 0; });
        (await Auth(harness, s => s.RefreshAsync(s3.RefreshToken.RawToken).SessionAsync())).Should().BeNull();
        (await Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", "yeni-cok-uzun-sifre-456")))).Should().NotBeNull();
        var old = () => Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", Password)));
        await old.Should().ThrowAsync<BadCredentialsException>();

        var s4 = await Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", "yeni-cok-uzun-sifre-456")));
        await Auth(harness, async s => { await s.LogoutAllAsync(registered.Id); return 0; });
        (await Auth(harness, s => s.RefreshAsync(s4.RefreshToken.RawToken).SessionAsync())).Should().BeNull();
    }

    [Fact]
    public async Task ChangeEmail_requiresVerifiedAccount_sendsVerificationToNewAddressAndNoticeToOldOne()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness);

        var unverified = () => Auth(harness, s => s.ChangeEmailAsync(registered.Id, new ChangeEmailRequest(Password, null, "yeni@example.com")));
        await unverified.Should().ThrowAsync<EmailNotVerifiedException>();

        await db.ExecuteAsync("UPDATE users SET email_verified = TRUE");
        harness.Clock.Advance(TimeSpan.FromMinutes(2));   // kayıttaki doğrulama token'ının bekleme süresi geçsin
        await Auth(harness, async s => { await s.ChangeEmailAsync(registered.Id, new ChangeEmailRequest(Password, null, "Yeni@Example.com")); return 0; });

        (await db.StringsAsync("SELECT email || '|' || pending_email FROM users")).Should().Equal("ayse@example.com|yeni@example.com");
        var mail = _verification.Events.Last();
        (mail.Email, mail.Purpose).Should().Be(("yeni@example.com", VerificationPurpose.EMAIL_CHANGE));
        var notice = _notices.Events.Should().ContainSingle().Subject;
        (notice.CurrentEmail, notice.NewEmail).Should().Be(("ayse@example.com", "yeni@example.com"));

        // hemen ikinci istek: bekleme süresi (Java hatası #4: 429)
        var again = () => Auth(harness, s => s.ChangeEmailAsync(registered.Id, new ChangeEmailRequest(Password, null, "baska@example.com")));
        await again.Should().ThrowAsync<VerificationResendTooSoonException>();
        (await db.StringsAsync("SELECT pending_email FROM users")).Should().Equal("yeni@example.com");   // reddedilen istek geri alındı
        _notices.Events.Should().HaveCount(1);
    }

    // ---------- Google ----------

    private static async Task InsertGoogleOnlyUserAsync(TestDatabase db, string email, string sub)
    {
        var id = await InsertUserAsync(db, email, verified: true);
        await db.ExecuteAsync("INSERT INTO user_identities (user_id, provider, provider_user_id) VALUES (@u, 'GOOGLE', @s)", ("u", id), ("s", sub));
    }

    private static Task<T> GoogleService<T>(TestHarness harness, Func<IGoogleAuthService, Task<T>> action)
        => WithScopeAsync(harness, sp => action(sp.GetRequiredService<IGoogleAuthService>()));

    private static void GivenGoogle(TestHarness harness, GoogleProfile profile)
        => harness.CreateScope().ServiceProvider.GetRequiredService<IGoogleIdTokenVerifier>()
            .VerifyAsync("token", Arg.Any<CancellationToken>()).Returns(profile);

    [Fact]
    public async Task GoogleLogin_newUser_isCreatedVerifiedWithoutPassword_andSecondLoginReusesTheIdentity()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        GivenGoogle(harness, new GoogleProfile("sub-1", "Yeni@Example.com", true, "Ayşe", null));

        var first = await GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")));
        var second = await GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")));

        first.AccessToken.Should().EndWith("-True");
        second.Should().NotBeNull();
        (await db.StringsAsync("SELECT email || '|' || email_verified FROM users")).Should().Equal("yeni@example.com|true");
        (await db.StringsAsync("SELECT provider || '|' || provider_user_id FROM user_identities")).Should().Equal("GOOGLE|sub-1");
        (await db.ScalarAsync<DateTimeOffset>("SELECT last_login_at FROM user_identities")).Should().Be(Now);
    }

    [Fact]
    public async Task GoogleLogin_unverifiedLocalAccount_isTakenOver_theAttackersPasswordAndSessionsAndProfileAreGone()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness, "kurban@example.com");   // saldırgan önceden kayıt oldu
        var attackerSession = await Auth(harness, s => s.LoginAsync(new LoginRequest("kurban@example.com", Password)));
        await db.ExecuteAsync("UPDATE users SET phone = '+905551234567', birthday = DATE '1990-01-01' WHERE id = @id", ("id", registered.Id));
        GivenGoogle(harness, new GoogleProfile("sub-victim", "kurban@example.com", true, "Gerçek", "Sahip"));

        await GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")));

        (await db.StringsAsync("SELECT provider FROM user_identities ORDER BY provider")).Should().Equal("GOOGLE");   // LOCAL şifre silindi
        (await db.StringsAsync("SELECT first_name || '|' || last_name || '|' || COALESCE(phone, '-') || '|' || COALESCE(birthday::text, '-') || '|' || email_verified FROM users"))
            .Should().Equal("Gerçek|Sahip|-|-|true");
        (await Auth(harness, s => s.RefreshAsync(attackerSession.RefreshToken.RawToken).SessionAsync())).Should().BeNull();
        var attackerLogin = () => Auth(harness, s => s.LoginAsync(new LoginRequest("kurban@example.com", Password)));
        await attackerLogin.Should().ThrowAsync<BadCredentialsException>();
    }

    [Fact]
    public async Task GoogleLogin_verifiedLocalAccount_isJustLinked_andKeepsItsPassword()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness, "ayse@example.com");
        await db.ExecuteAsync("UPDATE users SET email_verified = TRUE");
        GivenGoogle(harness, new GoogleProfile("sub-1", "ayse@example.com", true, "Başka", "Ad"));

        await GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")));

        (await db.StringsAsync("SELECT provider FROM user_identities ORDER BY provider")).Should().Equal("GOOGLE", "LOCAL");
        (await db.StringsAsync("SELECT first_name FROM users")).Should().Equal("Ayşe");   // profil dokunulmadı
        (await Auth(harness, s => s.LinkedProvidersAsync(registered.Id))).Should().Equal(AuthProvider.LOCAL, AuthProvider.GOOGLE);
    }

    [Fact]
    public async Task GoogleLogin_unverifiedTakeoverOfAccountPendingDeletion_restoresTheUserAndLogsIn()
    {
        // Opus bulgusu 7: saldırgan kurbanın e-postasıyla kayıt olup hesap silme istedi; kurban Google ile girince hesap geri gelir
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness, "kurban@example.com");
        await db.ExecuteAsync("UPDATE users SET deleted_at = @d", ("d", Now.AddDays(-1)));
        GivenGoogle(harness, new GoogleProfile("sub-victim", "kurban@example.com", true, "Gerçek", "Sahip"));

        var session = await GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")));

        session.AccessToken.Should().Be($"access-{registered.Id}-True");
        (await db.ScalarAsync<DateTimeOffset?>("SELECT deleted_at FROM users")).Should().BeNull();
        (await db.StringsAsync("SELECT provider FROM user_identities ORDER BY provider")).Should().Equal("GOOGLE");
    }

    [Fact]
    public async Task GoogleLogin_verifiedAccountPendingDeletion_stays403_andRestoreWorksWithGoogle()
    {
        // Doğrulanmış hesabın silme isteği Google girişiyle sessizce kalkmaz (Java paritesi); /google/restore ile bilinçli geri alınır
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness, "ayse@example.com");
        await db.ExecuteAsync("UPDATE users SET email_verified = TRUE, deleted_at = @d", ("d", Now.AddDays(-1)));
        GivenGoogle(harness, new GoogleProfile("sub-1", "ayse@example.com", true, "Ayşe", null));

        var login = () => GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")));
        await login.Should().ThrowAsync<AccountPendingDeletionException>();
        // exception transaction'ı geri aldı: bağlama da yazılmadı (Java'da da @Transactional geri alırdı)
        (await db.ScalarAsync<long>("SELECT count(*) FROM user_identities WHERE provider = 'GOOGLE'")).Should().Be(0);
        (await db.ScalarAsync<DateTimeOffset?>("SELECT deleted_at FROM users")).Should().NotBeNull();

        await db.ExecuteAsync("INSERT INTO user_identities (user_id, provider, provider_user_id) VALUES (@u, 'GOOGLE', 'sub-1')", ("u", registered.Id));
        await GoogleService(harness, async s => { await s.RestoreAsync(new GoogleLoginRequest("token")); return 0; });
        (await db.ScalarAsync<DateTimeOffset?>("SELECT deleted_at FROM users")).Should().BeNull();
    }

    // ---- Opus bulgusu 6: eşzamanlı ilk Google girişi ----

    private TestHarness RacingHarness(TestDatabase db, bool waitOnGoogleLookup = false, bool waitOnLocalLookup = false)
    {
        var gate = new BarrierGate(2);
        return Harness(db, services => services.AddScoped<FinSight.Modules.Auth.Repositories.IUserIdentityRepository>(sp =>
            new BarrierUserIdentityRepository(
                ActivatorUtilities.CreateInstance<FinSight.Modules.Auth.Repositories.UserIdentityRepository>(sp), gate, waitOnGoogleLookup, waitOnLocalLookup)));
    }

    [Fact]
    public async Task GoogleLogin_twoParallelFirstLoginsWithTheSameProfile_bothSucceedWithOneUserAndOneIdentity()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = RacingHarness(db, waitOnGoogleLookup: true);
        GivenGoogle(harness, new GoogleProfile("sub-race", "yeni@example.com", true, "Ayşe", null));

        var sessions = await Task.WhenAll(
            Task.Run(() => GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")))),
            Task.Run(() => GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")))));

        sessions.Should().AllSatisfy(s => s.AccessToken.Should().EndWith("-True"));
        sessions.Select(s => s.AccessToken).Distinct().Should().ContainSingle("ikisi de aynı kullanıcıya girdi");
        (await db.ScalarAsync<long>("SELECT count(*) FROM users")).Should().Be(1);
        (await db.StringsAsync("SELECT provider || '|' || provider_user_id FROM user_identities")).Should().Equal("GOOGLE|sub-race");
    }

    [Fact]
    public async Task GoogleLogin_twoParallelFirstLoginsLinkingTheSameVerifiedLocalAccount_bothSucceedWithOneIdentity()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = RacingHarness(db, waitOnGoogleLookup: true);
        await Register(harness, "ayse@example.com");
        await db.ExecuteAsync("UPDATE users SET email_verified = TRUE");
        GivenGoogle(harness, new GoogleProfile("sub-race-2", "ayse@example.com", true, "Ayşe", null));

        var sessions = await Task.WhenAll(
            Task.Run(() => GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")))),
            Task.Run(() => GoogleService(harness, s => s.LoginAsync(new GoogleLoginRequest("token")))));

        sessions.Should().HaveCount(2);
        (await db.StringsAsync("SELECT provider FROM user_identities ORDER BY provider")).Should().Equal("GOOGLE", "LOCAL");
    }

    // ---- Opus bulgusu 8: Google-only hesapta eşzamanlı şifre belirleme ----

    [Fact]
    public async Task ChangePassword_twoParallelFirstPasswordsOnAGoogleOnlyAccount_bothSucceedAndLeaveOneLocalIdentity()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = RacingHarness(db, waitOnLocalLookup: true);
        var userId = await InsertUserAsync(db, "g@example.com", verified: true);
        await db.ExecuteAsync("INSERT INTO user_identities (user_id, provider, provider_user_id) VALUES (@u, 'GOOGLE', 'sub-g')", ("u", userId));
        harness.CreateScope().ServiceProvider.GetRequiredService<IGoogleIdTokenVerifier>()
            .VerifyAsync("token", Arg.Any<CancellationToken>()).Returns(new GoogleProfile("sub-g", "g@example.com", true, "G", null));

        await Task.WhenAll(
            Task.Run(() => Auth(harness, s => s.ChangePasswordAsync(userId, new ChangePasswordRequest(null, "token", "yeni-cok-uzun-sifre-456")))),
            Task.Run(() => Auth(harness, s => s.ChangePasswordAsync(userId, new ChangePasswordRequest(null, "token", "baska-cok-uzun-sifre-789")))));

        (await db.ScalarAsync<long>("SELECT count(*) FROM user_identities WHERE provider = 'LOCAL'")).Should().Be(1);
        (await db.ScalarAsync<string>("SELECT password_hash FROM user_identities WHERE provider = 'LOCAL'")).Should().StartWith("$2a$10$");
    }

    // ---- Opus K9#1: login/restore kimliği okumadan ÖNCE kullanıcı kilidini alır (eski şifreyle açılan oturum iptalden kaçmasın) ----

    private static async Task<(Npgsql.NpgsqlConnection Connection, Npgsql.NpgsqlTransaction Tx)> HoldUserLockAsync(TestDatabase db, long userId)
    {
        var connection = await db.OpenAsync();
        var tx = await connection.BeginTransactionAsync();
        await using var cmd = new Npgsql.NpgsqlCommand("SELECT pg_advisory_xact_lock(@ns, @id)", connection, tx);
        cmd.Parameters.AddWithValue("ns", Modules.Auth.Repositories.RefreshTokenRepository.LockNamespace);
        cmd.Parameters.AddWithValue("id", (int)userId);
        await cmd.ExecuteNonQueryAsync();
        return (connection, tx);
    }

    [Fact]
    public async Task Login_waitsForTheUsersLock_butAnUnknownEmailDoesNot()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness);
        var (connection, tx) = await HoldUserLockAsync(db, registered.Id);
        await using var _ = connection;
        await using var __ = tx;

        var unknown = () => Auth(harness, s => s.LoginAsync(new LoginRequest("yok@example.com", Password)));
        await unknown.Should().ThrowAsync<BadCredentialsException>();   // kullanıcı yok: kilit yok, beklemez

        var pending = Task.Run(() => Auth(harness, s => s.LoginAsync(new LoginRequest("ayse@example.com", Password))));
        (await Task.WhenAny(pending, Task.Delay(TimeSpan.FromMilliseconds(800)))).Should().NotBe(pending, "login kullanıcı kilidini beklemeli");
        await tx.CommitAsync();
        (await pending.WaitAsync(TimeSpan.FromSeconds(10))).Should().NotBeNull();
    }

    [Fact]
    public async Task RestoreAccount_waitsForTheUsersLock()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);
        var registered = await Register(harness);
        await Auth(harness, s => s.RequestAccountDeletionAsync(registered.Id, new ConfirmPasswordRequest(Password, null)));
        var (connection, tx) = await HoldUserLockAsync(db, registered.Id);
        await using var _ = connection;
        await using var __ = tx;

        var pending = Task.Run(() => Auth(harness, s => s.RestoreAccountAsync(new LoginRequest("ayse@example.com", Password))));
        (await Task.WhenAny(pending, Task.Delay(TimeSpan.FromMilliseconds(800)))).Should().NotBe(pending, "restore kullanıcı kilidini beklemeli");
        await tx.CommitAsync();
        await pending.WaitAsync(TimeSpan.FromSeconds(10));
        (await db.ScalarAsync<long>("SELECT count(*) FROM users WHERE deleted_at IS NULL")).Should().Be(1);
    }

    [Fact]
    public async Task Login_racingWithChangePassword_neverLeavesAnActiveSessionOpenedWithTheOldPassword()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);

        for (var i = 0; i < 25; i++)
        {
            var email = $"race{i}@example.com";
            var registered = await Register(harness, email);
            var delay = TimeSpan.FromMilliseconds((i % 10) * 15);   // login'in bcrypt'i change-password'ün commit'iyle farklı noktalarda kesişsin

            var results = await Task.WhenAll(
                Task.Run(async () =>
                {
                    try
                    {
                        await Auth(harness, s => s.ChangePasswordAsync(registered.Id, new ChangePasswordRequest(Password, null, "yeni-cok-uzun-sifre-456")));
                        return true;
                    }
                    catch (Exception)
                    {
                        return false;
                    }
                }),
                Task.Run(async () =>
                {
                    await Task.Delay(delay);
                    try
                    {
                        await Auth(harness, s => s.LoginAsync(new LoginRequest(email, Password)));
                        return true;
                    }
                    catch (BadCredentialsException)
                    {
                        return false;
                    }
                }));

            results[0].Should().BeTrue($"yineleme {i}: şifre değişmeli");
            (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE user_id = @u AND revoked_at IS NULL", ("u", registered.Id)))
                .Should().Be(0, $"yineleme {i}: eski şifreyle açılan oturum (login 200 = {results[1]}) iptalden kaçmamalı");
        }
    }

    [Fact]
    public async Task Login_racingWithAccountDeletion_neverLeavesAnActiveSession()
    {
        await using var db = await fixture.CreateDatabaseAsync();
        await using var harness = Harness(db);

        for (var i = 0; i < 25; i++)
        {
            var email = $"del{i}@example.com";
            var registered = await Register(harness, email);
            var delay = TimeSpan.FromMilliseconds((i % 10) * 15);

            await Task.WhenAll(
                Task.Run(() => Auth(harness, s => s.RequestAccountDeletionAsync(registered.Id, new ConfirmPasswordRequest(Password, null)))),
                Task.Run(async () =>
                {
                    await Task.Delay(delay);
                    try
                    {
                        await Auth(harness, s => s.LoginAsync(new LoginRequest(email, Password)));
                    }
                    catch (Exception e) when (e is BadCredentialsException or AccountPendingDeletionException)
                    {
                    }
                }));

            (await db.ScalarAsync<long>("SELECT count(*) FROM refresh_tokens WHERE user_id = @u AND revoked_at IS NULL", ("u", registered.Id)))
                .Should().Be(0, $"yineleme {i}: silinme bekleyen hesapta aktif oturum kalmamalı");
        }
    }
}
