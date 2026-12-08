using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Events;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Web;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FinSight.UnitTests.Auth;

// Java AuthServiceTest. Fark: Java'da AuthenticationManager mock'lanırdı; C#'ta kimlik doğrulama AuthService'in içinde
// (IUserService.FindIdByEmail + LOCAL kimlik + IPasswordHasher.Verify), testler bu üç bağımlılığı kurar.
public class AuthServiceTests
{
    private static readonly DateTimeOffset FixedNow = DateTimeOffset.Parse("2026-12-05T12:00:00Z");
    private const long UserId = 2;
    private const string Email = "mehmet@example.com";
    private const string Password = "cok-uzun-bir-sifre-123";
    private const string Hash = "$2a$10$fake-hash-for-test";

    private readonly IUserService _userService = Substitute.For<IUserService>();
    private readonly IUserIdentityRepository _identities = Substitute.For<IUserIdentityRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly IJwtService _jwt = Substitute.For<IJwtService>();
    private readonly IEmailVerificationService _emailVerification = Substitute.For<IEmailVerificationService>();
    private readonly IDomainEvents _events = Substitute.For<IDomainEvents>();
    private readonly IRefreshTokenService _refreshTokens = Substitute.For<IRefreshTokenService>();
    private readonly IGoogleIdTokenVerifier _google = Substitute.For<IGoogleIdTokenVerifier>();
    private readonly IRefreshTokenRepository _refreshTokenRepository = Substitute.For<IRefreshTokenRepository>();
    private readonly AuthService _authService;

    public AuthServiceTests()
    {
        _authService = new AuthService(_userService, _identities, _hasher, new FakeTimeProvider(FixedNow), _jwt,
            _emailVerification, _events, new AccountDeletionPolicy(TimeSpan.FromDays(30)), _refreshTokens, _google,
            new PassThroughUnitOfWork(), _refreshTokenRepository);
    }

    // Başarılı kimlik doğrulama: kullanıcı var, LOCAL kimlik var, şifre eşleşir
    private UserIdentity StubSuccessfulAuthentication()
    {
        var identity = UserIdentity.Local(UserId, Hash);
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(UserId);
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns(identity);
        _hasher.Verify(Password, Hash).Returns(true);
        return identity;
    }

    private UserIdentity GivenLocalIdentity(bool passwordMatches, string password = Password)
    {
        var identity = UserIdentity.Local(UserId, Hash);
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns(identity);
        _hasher.Verify(password, Hash).Returns(passwordMatches);
        return identity;
    }

    private void GivenStatus(bool verified) => _userService.FindEmailStatusAsync(UserId, Arg.Any<CancellationToken>()).Returns(new EmailStatus(Email, verified));

    private UserIdentity SavedIdentity()
    {
        var call = _identities.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IUserIdentityRepository.Add));
        return (UserIdentity)call.GetArguments()[0]!;
    }

    // ---------- Register ----------

    [Fact]
    public async Task Register_newEmail_issuesTokenAndRaisesEventAfterSavingIdentity()
    {
        _userService.ExistsByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(false);
        _userService.CreateUserAsync("Mehmet", "Yılmaz", Email, Arg.Any<CancellationToken>()).Returns(new CreatedUser(UserId, Email));
        _hasher.Hash(Password).Returns(Hash);
        _emailVerification.IssueTokenAsync(UserId, Email, Arg.Any<CancellationToken>()).Returns("raw-token");
        VerificationEmailRequested? raised = null;
        _events.When(e => e.Raise(Arg.Any<VerificationEmailRequested>())).Do(c => raised = c.Arg<VerificationEmailRequested>());

        var response = await _authService.RegisterAsync(new RegisterRequest("Mehmet", "Yılmaz", Email, Password));

        response.Should().Be(new RegisterResponse(Email));
        Received.InOrder(() =>
        {
            _identities.Add(Arg.Any<UserIdentity>());
            _emailVerification.IssueTokenAsync(UserId, Email, Arg.Any<CancellationToken>());
            _events.Raise(Arg.Any<VerificationEmailRequested>());
        });
        raised.Should().NotBeNull();
        raised!.Purpose.Should().Be(VerificationPurpose.REGISTRATION);
        raised.UserId.Should().Be(UserId);
        raised.Email.Should().Be(Email);
        raised.RawToken.Should().Be("raw-token");
    }

    [Fact]
    public async Task Register_newEmail_savesPasswordHashNotRawPassword()
    {
        _userService.ExistsByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(false);
        _userService.CreateUserAsync("Mehmet", "Yılmaz", Email, Arg.Any<CancellationToken>()).Returns(new CreatedUser(UserId, Email));
        _hasher.Hash(Password).Returns(Hash);

        await _authService.RegisterAsync(new RegisterRequest("Mehmet", "Yılmaz", Email, Password));

        var saved = SavedIdentity();
        saved.UserId.Should().Be(UserId);
        saved.PasswordHash.Should().Be(Hash);
    }

    [Fact]
    public async Task Register_emailAlreadyExists_returnsSameResponseSilently_andStillHashes()
    {
        _userService.ExistsByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        _hasher.Hash(Password).Returns(Hash);

        var response = await _authService.RegisterAsync(new RegisterRequest("Mehmet", "Yılmaz", "  Mehmet@Example.com ", Password));

        response.Should().Be(new RegisterResponse(Email));
        await _userService.DidNotReceiveWithAnyArgs().CreateUserAsync(default!, default, default!, default);
        _identities.ReceivedCalls().Should().BeEmpty();
        _emailVerification.ReceivedCalls().Should().BeEmpty();
        _events.ReceivedCalls().Should().BeEmpty();
        // Zamanlama kanalı: mevcut e-posta yolu da yeni kayıt kadar BCrypt hash'i hesaplar
        _hasher.Received(1).Hash(Password);
    }

    [Fact]
    public async Task Register_newEmail_andExistingEmail_bothCallTheHasherExactlyOnce()
    {
        _userService.ExistsByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false, true);
        _userService.CreateUserAsync("Mehmet", "Yılmaz", Email, Arg.Any<CancellationToken>()).Returns(new CreatedUser(UserId, Email));
        _hasher.Hash(Password).Returns(Hash);

        await _authService.RegisterAsync(new RegisterRequest("Mehmet", "Yılmaz", Email, Password));
        _hasher.Received(1).Hash(Password);
        _hasher.ClearReceivedCalls();
        await _authService.RegisterAsync(new RegisterRequest("Mehmet", "Yılmaz", Email, Password));

        _hasher.Received(1).Hash(Password);
    }

    [Fact]
    public async Task Register_uniqueViolationRace_returnsSameResponseInsteadOfThrowing()
    {
        _userService.ExistsByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(false);
        _userService.CreateUserAsync("Mehmet", "Yılmaz", Email, Arg.Any<CancellationToken>()).ThrowsAsync(new EmailAlreadyExistsException(Email));
        _hasher.Hash(Password).Returns(Hash);

        var response = await _authService.RegisterAsync(new RegisterRequest("Mehmet", "Yılmaz", Email, Password));

        response.Should().Be(new RegisterResponse(Email));
        _identities.ReceivedCalls().Should().BeEmpty();
        _events.ReceivedCalls().Should().BeEmpty();
        _hasher.Received(1).Hash(Password);
    }

    // ---------- Login ----------

    [Fact]
    public async Task Login_validCredentials_recordsLoginTimeAndReturnsAccessAndRefreshToken()
    {
        var identity = StubSuccessfulAuthentication();
        GivenStatus(true);
        var refresh = new IssuedRefreshToken("raw-refresh", FixedNow.AddDays(14));
        _refreshTokens.StartSessionAsync(UserId, Arg.Any<CancellationToken>()).Returns(refresh);
        _jwt.GenerateAccessToken(UserId, true).Returns("test-token");
        _jwt.AccessTokenTtlSeconds.Returns(300L);

        var session = await _authService.LoginAsync(new LoginRequest(Email, Password));

        identity.LastLoginAt.Should().Be(FixedNow);
        session.AccessToken.Should().Be("test-token");
        session.ExpiresIn.Should().Be(300L);
        session.RefreshToken.Should().Be(refresh);
    }

    [Fact]
    public async Task Login_wrongPassword_throwsAndDoesNotIssueToken()
    {
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(UserId);
        GivenLocalIdentity(passwordMatches: false, password: "yanlis-sifre-123456");

        var act = () => _authService.LoginAsync(new LoginRequest(Email, "yanlis-sifre-123456"));

        await act.Should().ThrowAsync<BadCredentialsException>();
        _jwt.DidNotReceiveWithAnyArgs().GenerateAccessToken(default, default);
        await _refreshTokens.DidNotReceiveWithAnyArgs().StartSessionAsync(default, default);
    }

    [Fact]
    public async Task Login_unknownEmail_verifiesAgainstDummyHashAndThrowsBadCredentials()
    {
        // AuthUserDetailsService'in işi: olmayan kullanıcıda da Verify(raw, null) çalışır (süre farkı user enumeration'a yol açmasın)
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns((long?)null);

        var act = () => _authService.LoginAsync(new LoginRequest(Email, Password));

        await act.Should().ThrowAsync<BadCredentialsException>();
        _hasher.Received(1).Verify(Password, null);
        _jwt.DidNotReceiveWithAnyArgs().GenerateAccessToken(default, default);
    }

    [Fact]
    public async Task Login_googleOnlyAccountWithoutLocalIdentity_behavesLikeBadCredentialsAndStillVerifiesDummyHash()
    {
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(UserId);
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns((UserIdentity?)null);

        var act = () => _authService.LoginAsync(new LoginRequest(Email, Password));

        await act.Should().ThrowAsync<BadCredentialsException>();
        _hasher.Received(1).Verify(Password, null);
    }

    [Fact]
    public async Task Login_anyRequest_sendsEmailAsPrincipalAndPasswordAsCredentials()
    {
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(UserId);
        GivenLocalIdentity(passwordMatches: false);

        var act = () => _authService.LoginAsync(new LoginRequest(Email, Password));

        await act.Should().ThrowAsync<BadCredentialsException>();
        await _userService.Received(1).FindIdByEmailAsync(Email, Arg.Any<CancellationToken>());
        _hasher.Received(1).Verify(Password, Hash);
    }

    // ---------- Faz 4 kararı: doğrulanmamış kullanıcı login olabilir ----------

    [Fact]
    public async Task Login_unverifiedUser_stillGetsTokenWithEmailVerifiedClaimFalse()
    {
        StubSuccessfulAuthentication();
        GivenStatus(false);
        _refreshTokens.StartSessionAsync(UserId, Arg.Any<CancellationToken>()).Returns(new IssuedRefreshToken("raw-refresh", FixedNow.AddDays(14)));
        _jwt.GenerateAccessToken(UserId, false).Returns("test-token");

        var session = await _authService.LoginAsync(new LoginRequest(Email, Password));

        session.AccessToken.Should().Be("test-token");
    }

    // ---------- Silinme bekleyen hesapla login ----------

    [Fact]
    public async Task Login_pendingDeletion_throwsWithPurgeDateAndDoesNotIssueToken()
    {
        // 5 gün önce silme istenmiş, bekleme 30 gün → 25 gün sonra kalıcı silinir
        var requestedAt = FixedNow.AddDays(-5);
        StubSuccessfulAuthentication();
        _userService.FindDeletionRequestedAtAsync(UserId, Arg.Any<CancellationToken>()).Returns(requestedAt);

        var act = () => _authService.LoginAsync(new LoginRequest(Email, Password));

        (await act.Should().ThrowAsync<AccountPendingDeletionException>()).Which.PurgeAt.Should().Be(requestedAt.AddDays(30));
        _jwt.DidNotReceiveWithAnyArgs().GenerateAccessToken(default, default);
    }

    [Fact]
    public async Task Login_deletionPeriodPassedButNotPurgedYet_behavesLikeBadCredentials()
    {
        // purge job'u henüz çalışmadı ama süre doldu → hesap fiilen yok
        StubSuccessfulAuthentication();
        _userService.FindDeletionRequestedAtAsync(UserId, Arg.Any<CancellationToken>()).Returns(FixedNow.AddDays(-30));

        var act = () => _authService.LoginAsync(new LoginRequest(Email, Password));

        await act.Should().ThrowAsync<BadCredentialsException>();
        _jwt.DidNotReceiveWithAnyArgs().GenerateAccessToken(default, default);
    }

    [Fact]
    public async Task Login_pendingDeletionWithWrongPassword_throwsBadCredentialsNotPendingDeletion()
    {
        // yanlış şifrede hesabın silinme bekleyip beklemediği ASLA öğrenilmemeli
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(UserId);
        GivenLocalIdentity(passwordMatches: false, password: "yanlis-sifre-123456");

        var act = () => _authService.LoginAsync(new LoginRequest(Email, "yanlis-sifre-123456"));

        await act.Should().ThrowAsync<BadCredentialsException>();
        await _userService.DidNotReceiveWithAnyArgs().FindDeletionRequestedAtAsync(default, default);
    }

    // ---------- Şifre değiştirme ----------

    // ---------- Login/Restore: kullanıcı kilidi (Opus K9#1) ----------

    [Fact]
    public async Task Login_locksTheUserBeforeReadingTheIdentityAndVerifyingThePassword()
    {
        StubSuccessfulAuthentication();
        GivenStatus(true);

        await _authService.LoginAsync(new LoginRequest(Email, Password));

        Received.InOrder(() =>
        {
            _refreshTokenRepository.LockUserAsync(UserId, Arg.Any<CancellationToken>());
            _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>());
            _hasher.Verify(Password, Hash);
        });
    }

    [Fact]
    public async Task Login_unknownEmail_takesNoLockButStillVerifiesDummyHash()
    {
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns((long?)null);

        var act = () => _authService.LoginAsync(new LoginRequest(Email, Password));

        await act.Should().ThrowAsync<BadCredentialsException>();
        await _refreshTokenRepository.DidNotReceiveWithAnyArgs().LockUserAsync(default, default);
        _hasher.Received(1).Verify(Password, null);
    }

    [Fact]
    public async Task RestoreAccount_locksTheUserBeforeReadingTheIdentity()
    {
        StubSuccessfulAuthentication();
        _userService.FindDeletionRequestedAtAsync(UserId, Arg.Any<CancellationToken>()).Returns((DateTimeOffset?)null);

        await _authService.RestoreAccountAsync(new LoginRequest(Email, Password));

        Received.InOrder(() =>
        {
            _refreshTokenRepository.LockUserAsync(UserId, Arg.Any<CancellationToken>());
            _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task ChangePassword_correctCurrentPassword_storesNewHash()
    {
        var identity = GivenLocalIdentity(passwordMatches: true);
        _hasher.Hash("yeni-cok-uzun-sifre-456").Returns("new-hash");

        await _authService.ChangePasswordAsync(UserId, new ChangePasswordRequest(Password, null, "yeni-cok-uzun-sifre-456"));

        // Add yok: dirty checking. Tüm oturumlar kapanır
        identity.PasswordHash.Should().Be("new-hash");
        await _refreshTokens.Received(1).RevokeAllForUserAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePassword_wrongCurrentPassword_throwsAndKeepsOldHash()
    {
        var identity = GivenLocalIdentity(passwordMatches: false, password: "yanlis-sifre-123456");

        var act = () => _authService.ChangePasswordAsync(UserId, new ChangePasswordRequest("yanlis-sifre-123456", null, "yeni-cok-uzun-sifre-456"));

        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();
        identity.PasswordHash.Should().Be(Hash);
        _hasher.DidNotReceiveWithAnyArgs().Hash(default!);
        await _refreshTokens.DidNotReceiveWithAnyArgs().RevokeAllForUserAsync(default, default);
    }

    // ---------- Hesap silme isteği ----------

    [Fact]
    public async Task RequestAccountDeletion_correctPassword_marksUserForDeletionAtCurrentTime()
    {
        GivenLocalIdentity(passwordMatches: true);

        await _authService.RequestAccountDeletionAsync(UserId, new ConfirmPasswordRequest(Password, null));

        // işaretlenir ve tüm oturumlar kapanır
        await _userService.Received(1).RequestDeletionAsync(UserId, FixedNow, Arg.Any<CancellationToken>());
        await _refreshTokens.Received(1).RevokeAllForUserAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RequestAccountDeletion_wrongPassword_throwsAndDeletesNothing()
    {
        GivenLocalIdentity(passwordMatches: false, password: "yanlis-sifre-123456");

        var act = () => _authService.RequestAccountDeletionAsync(UserId, new ConfirmPasswordRequest("yanlis-sifre-123456", null));

        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();
        await _userService.DidNotReceiveWithAnyArgs().RequestDeletionAsync(default, default, default);
        await _refreshTokens.DidNotReceiveWithAnyArgs().RevokeAllForUserAsync(default, default);
    }

    // ---------- Geri alma ----------

    [Fact]
    public async Task RestoreAccount_pendingDeletionWithinPeriod_restoresUser()
    {
        StubSuccessfulAuthentication();
        _userService.FindDeletionRequestedAtAsync(UserId, Arg.Any<CancellationToken>()).Returns(FixedNow.AddDays(-10));

        await _authService.RestoreAccountAsync(new LoginRequest(Email, Password));

        await _userService.Received(1).RestoreAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RestoreAccount_notPendingDeletion_doesNothing()
    {
        StubSuccessfulAuthentication();

        await _authService.RestoreAccountAsync(new LoginRequest(Email, Password));

        await _userService.DidNotReceiveWithAnyArgs().RestoreAsync(default, default);
    }

    [Fact]
    public async Task RestoreAccount_periodAlreadyPassed_throwsBadCredentialsAndDoesNotRestore()
    {
        StubSuccessfulAuthentication();
        _userService.FindDeletionRequestedAtAsync(UserId, Arg.Any<CancellationToken>()).Returns(FixedNow.AddDays(-31));

        var act = () => _authService.RestoreAccountAsync(new LoginRequest(Email, Password));

        await act.Should().ThrowAsync<BadCredentialsException>();
        await _userService.DidNotReceiveWithAnyArgs().RestoreAsync(default, default);
    }

    [Fact]
    public async Task RestoreAccount_wrongPassword_throwsBadCredentialsAndTouchesNoUserData()
    {
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(UserId);
        GivenLocalIdentity(passwordMatches: false, password: "yanlis-sifre-123456");

        var act = () => _authService.RestoreAccountAsync(new LoginRequest(Email, "yanlis-sifre-123456"));

        await act.Should().ThrowAsync<BadCredentialsException>();
        // Java'da verifyNoInteractions(userService) idi; C#'ta e-posta araması kimlik doğrulamanın parçası, başka hiçbir çağrı yok
        await _userService.DidNotReceiveWithAnyArgs().FindDeletionRequestedAtAsync(default, default);
        await _userService.DidNotReceiveWithAnyArgs().RestoreAsync(default, default);
    }

    // ---------- Email değiştirme ----------

    [Fact]
    public async Task ChangeEmail_verifiedUserCorrectPassword_requestsChangeAndSendsVerificationToNewAddress()
    {
        GivenLocalIdentity(passwordMatches: true);
        GivenStatus(true);
        _userService.RequestEmailChangeAsync(UserId, "Yeni@Example.com", Arg.Any<CancellationToken>()).Returns("yeni@example.com");
        EmailChangeNoticeRequested? notice = null;
        _events.When(e => e.Raise(Arg.Any<EmailChangeNoticeRequested>())).Do(c => notice = c.Arg<EmailChangeNoticeRequested>());

        await _authService.ChangeEmailAsync(UserId, new ChangeEmailRequest(Password, null, "Yeni@Example.com"));

        // doğrulama maili NORMALİZE yeni adrese gider, ESKİ adrese de uyarı olayı yayınlanır
        Received.InOrder(() =>
        {
            _userService.RequestEmailChangeAsync(UserId, "Yeni@Example.com", Arg.Any<CancellationToken>());
            _emailVerification.SendVerificationAsync(UserId, "yeni@example.com", VerificationPurpose.EMAIL_CHANGE, Arg.Any<CancellationToken>());
        });
        notice.Should().NotBeNull();
        notice!.CurrentEmail.Should().Be(Email);
        notice.NewEmail.Should().Be("yeni@example.com");
    }

    [Fact]
    public async Task ChangeEmail_unverifiedUser_throwsEmailNotVerifiedAndChangesNothing()
    {
        GivenLocalIdentity(passwordMatches: true);
        GivenStatus(false);

        var act = () => _authService.ChangeEmailAsync(UserId, new ChangeEmailRequest(Password, null, "yeni@example.com"));

        await act.Should().ThrowAsync<EmailNotVerifiedException>();
        await _userService.DidNotReceiveWithAnyArgs().RequestEmailChangeAsync(default, default!, default);
        _emailVerification.ReceivedCalls().Should().BeEmpty();
        _events.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeEmail_wrongPassword_throwsAndChangesNothing()
    {
        GivenLocalIdentity(passwordMatches: false, password: "yanlis-sifre-123456");

        var act = () => _authService.ChangeEmailAsync(UserId, new ChangeEmailRequest("yanlis-sifre-123456", null, "yeni@example.com"));

        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();
        await _userService.DidNotReceiveWithAnyArgs().RequestEmailChangeAsync(default, default!, default);
        _emailVerification.ReceivedCalls().Should().BeEmpty();
    }

    // ---------- Refresh / logout ----------

    [Fact]
    public async Task Refresh_validToken_issuesAccessTokenWithFreshVerifiedClaim()
    {
        var next = new IssuedRefreshToken("next-refresh", FixedNow.AddDays(14));
        _refreshTokens.RotateAsync("old-refresh", Arg.Any<CancellationToken>()).Returns(RotationResult.Rotated(new RotatedSession(UserId, true, next)));
        _jwt.GenerateAccessToken(UserId, true).Returns("new-access");
        _jwt.AccessTokenTtlSeconds.Returns(300L);

        var result = await _authService.RefreshAsync("old-refresh");

        result.Should().Be(RefreshResult.Rotated(new AuthSession("new-access", 300L, next)));
    }

    [Fact]
    public async Task Refresh_invalidToken_returnsInvalidAndIssuesNothing()
    {
        _refreshTokens.RotateAsync("bad", Arg.Any<CancellationToken>()).Returns(RotationResult.Invalid);

        (await _authService.RefreshAsync("bad")).Should().Be(RefreshResult.Invalid);
        _jwt.DidNotReceiveWithAnyArgs().GenerateAccessToken(default, default);
    }

    [Fact]
    public async Task Refresh_lostTheRotationRace_returnsLostRaceDistinctFromInvalid()
    {
        _refreshTokens.RotateAsync("dup", Arg.Any<CancellationToken>()).Returns(RotationResult.LostRace);

        (await _authService.RefreshAsync("dup")).Should().Be(RefreshResult.LostRace);
        _jwt.DidNotReceiveWithAnyArgs().GenerateAccessToken(default, default);
    }

    [Fact]
    public async Task Logout_delegatesToRevokeSession()
    {
        await _authService.LogoutAsync("raw-refresh");

        await _refreshTokens.Received(1).RevokeSessionAsync("raw-refresh", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LogoutAll_revokesAllSessionsOfUser()
    {
        await _authService.LogoutAllAsync(UserId);

        await _refreshTokens.Received(1).RevokeAllForUserAsync(UserId, Arg.Any<CancellationToken>());
    }

    // ---------- Kimliği tekrar doğrulama: Google token'ı ve şifresiz (Google-only) hesaplar ----------

    private static readonly GoogleProfile OwnGoogle = new("google-sub-1", Email, true, "Mehmet", null);

    private void GivenLinkedGoogleIdentity()
        => _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.GOOGLE, Arg.Any<CancellationToken>())
            .Returns(UserIdentity.External(UserId, AuthProvider.GOOGLE, "google-sub-1"));

    [Fact]
    public async Task RequestAccountDeletion_withOwnGoogleToken_isAcceptedWithoutPassword()
    {
        _google.VerifyAsync("google-token", Arg.Any<CancellationToken>()).Returns(OwnGoogle);
        GivenLinkedGoogleIdentity();

        await _authService.RequestAccountDeletionAsync(UserId, new ConfirmPasswordRequest(null, "google-token"));

        await _userService.Received(1).RequestDeletionAsync(UserId, FixedNow, Arg.Any<CancellationToken>());
        await _refreshTokens.Received(1).RevokeAllForUserAsync(UserId, Arg.Any<CancellationToken>());
        _hasher.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task RequestAccountDeletion_googleTokenOfAnotherGoogleAccount_isRejected()
    {
        // geçerli bir Google token'ı ama bu kullanıcıya bağlı hesap değil
        _google.VerifyAsync("google-token", Arg.Any<CancellationToken>()).Returns(new GoogleProfile("baska-sub", Email, true, "X", null));
        GivenLinkedGoogleIdentity();

        var act = () => _authService.RequestAccountDeletionAsync(UserId, new ConfirmPasswordRequest(null, "google-token"));

        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();
        await _userService.DidNotReceiveWithAnyArgs().RequestDeletionAsync(default, default, default);
    }

    [Fact]
    public async Task RequestAccountDeletion_invalidGoogleToken_isRejectedAs400NotAs401()
    {
        // 401 frontend'de "access token düştü, refresh et" demektir; yeniden doğrulama hatası 400 olmalı
        _google.VerifyAsync("expired-token", Arg.Any<CancellationToken>()).Throws(new GoogleTokenInvalidException());

        var act = () => _authService.RequestAccountDeletionAsync(UserId, new ConfirmPasswordRequest(null, "expired-token"));

        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();
    }

    [Fact]
    public async Task RequestAccountDeletion_googleTokenButUserHasNoGoogleIdentity_isRejected()
    {
        _google.VerifyAsync("google-token", Arg.Any<CancellationToken>()).Returns(OwnGoogle);
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.GOOGLE, Arg.Any<CancellationToken>()).Returns((UserIdentity?)null);

        var act = () => _authService.RequestAccountDeletionAsync(UserId, new ConfirmPasswordRequest(null, "google-token"));

        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();
    }

    [Fact]
    public async Task RequestAccountDeletion_passwordForAccountWithoutPassword_isRejected()
    {
        // Google-only hesap, LOCAL kimlik yok
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns((UserIdentity?)null);

        var act = () => _authService.RequestAccountDeletionAsync(UserId, new ConfirmPasswordRequest(Password, null));

        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();
        await _userService.DidNotReceiveWithAnyArgs().RequestDeletionAsync(default, default, default);
    }

    [Fact]
    public async Task ChangePassword_googleOnlyAccountWithGoogleProof_createsFirstPasswordIdentity()
    {
        // "şifre belirleme"
        _google.VerifyAsync("google-token", Arg.Any<CancellationToken>()).Returns(OwnGoogle);
        GivenLinkedGoogleIdentity();
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns((UserIdentity?)null);
        _hasher.Hash("yeni-cok-uzun-sifre-456").Returns("new-hash");

        await _authService.ChangePasswordAsync(UserId, new ChangePasswordRequest(null, "google-token", "yeni-cok-uzun-sifre-456"));

        var saved = SavedIdentity();
        saved.Provider.Should().Be(AuthProvider.LOCAL);
        saved.PasswordHash.Should().Be("new-hash");
        await _refreshTokens.Received(1).RevokeAllForUserAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePassword_googleOnlyConcurrentFirstPassword_uniqueViolationRetriesAndUpdatesTheWinnersIdentity()
    {
        // Opus bulgusu 8: iki eşzamanlı "şifre belirleme" ikisi de LOCAL kimliği yok görür, ikincisinin INSERT'i uk_user_identities_user_provider'a çarpar
        _google.VerifyAsync("google-token", Arg.Any<CancellationToken>()).Returns(OwnGoogle);
        GivenLinkedGoogleIdentity();
        var winners = UserIdentity.Local(UserId, "winner-hash");
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns((UserIdentity?)null, winners);
        _hasher.Hash("yeni-cok-uzun-sifre-456").Returns("new-hash");
        _identities.When(i => i.Add(Arg.Any<UserIdentity>())).Do(_ => throw new Microsoft.EntityFrameworkCore.DbUpdateException("save failed",
            new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "uk_user_identities_user_provider")));

        await _authService.ChangePasswordAsync(UserId, new ChangePasswordRequest(null, "google-token", "yeni-cok-uzun-sifre-456"));

        winners.PasswordHash.Should().Be("new-hash");   // ikinci deneme mevcut kimliği buldu ve hash'i güncelledi
        _identities.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IUserIdentityRepository.Add)).Should().Be(1);
        await _refreshTokens.Received(1).RevokeAllForUserAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePassword_uniqueViolationOnAnotherConstraint_isNotRetried()
    {
        _google.VerifyAsync("google-token", Arg.Any<CancellationToken>()).Returns(OwnGoogle);
        GivenLinkedGoogleIdentity();
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns((UserIdentity?)null);
        _hasher.Hash("yeni-cok-uzun-sifre-456").Returns("new-hash");
        _identities.When(i => i.Add(Arg.Any<UserIdentity>())).Do(_ => throw new Microsoft.EntityFrameworkCore.DbUpdateException("save failed",
            new Npgsql.PostgresException("duplicate", "ERROR", "ERROR", "23505", constraintName: "uk_users_email")));

        var act = () => _authService.ChangePasswordAsync(UserId, new ChangePasswordRequest(null, "google-token", "yeni-cok-uzun-sifre-456"));

        await act.Should().ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>();
    }

    [Fact]
    public async Task ChangeEmail_withOwnGoogleToken_isAccepted()
    {
        _google.VerifyAsync("google-token", Arg.Any<CancellationToken>()).Returns(OwnGoogle);
        GivenLinkedGoogleIdentity();
        GivenStatus(true);
        _userService.RequestEmailChangeAsync(UserId, "yeni@example.com", Arg.Any<CancellationToken>()).Returns("yeni@example.com");

        await _authService.ChangeEmailAsync(UserId, new ChangeEmailRequest(null, "google-token", "yeni@example.com"));

        await _emailVerification.Received(1).SendVerificationAsync(UserId, "yeni@example.com", VerificationPurpose.EMAIL_CHANGE, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LinkedProviders_listsEveryLinkedLoginMethod()
    {
        _identities.FindAllByUserIdAsync(UserId, Arg.Any<CancellationToken>()).Returns(
            [UserIdentity.Local(UserId, Hash), UserIdentity.External(UserId, AuthProvider.GOOGLE, "google-sub-1")]);

        (await _authService.LinkedProvidersAsync(UserId)).Should().Equal(AuthProvider.LOCAL, AuthProvider.GOOGLE);
    }

    [Fact]
    public async Task RestorePending_pendingWithinPeriod_restores_andNotPending_doesNothing()
    {
        _userService.FindDeletionRequestedAtAsync(UserId, Arg.Any<CancellationToken>())
            .Returns(FixedNow.AddDays(-3), (DateTimeOffset?)null);

        await _authService.RestorePendingAsync(UserId);
        await _authService.RestorePendingAsync(UserId);

        await _userService.Received(1).RestoreAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IssueSession_unknownUser_throwsUserNotFound()
    {
        _userService.FindEmailStatusAsync(UserId, Arg.Any<CancellationToken>()).Returns((EmailStatus?)null);

        var act = () => _authService.IssueSessionAsync(UserId);

        await act.Should().ThrowAsync<UserNotFoundException>();
    }
}
