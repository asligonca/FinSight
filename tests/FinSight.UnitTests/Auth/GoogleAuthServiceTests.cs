using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Services;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace FinSight.UnitTests.Auth;

// Java GoogleAuthServiceTest
public class GoogleAuthServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T12:00:00Z");
    private const long UserId = 5;
    private static readonly GoogleLoginRequest Request = new("google-id-token");
    private static readonly GoogleProfile Profile = new("google-sub-1", "ayse@example.com", true, "Ayşe", "Yılmaz");
    private static readonly AuthSession Session = new("access", 300L, new IssuedRefreshToken("refresh", Now.AddDays(14)));

    private readonly IGoogleIdTokenVerifier _verifier = Substitute.For<IGoogleIdTokenVerifier>();
    private readonly IUserService _userService = Substitute.For<IUserService>();
    private readonly IUserIdentityRepository _identities = Substitute.For<IUserIdentityRepository>();
    private readonly IRefreshTokenService _refreshTokens = Substitute.For<IRefreshTokenService>();
    private readonly IAuthService _authService = Substitute.For<IAuthService>();
    private readonly GoogleAuthService _service;

    public GoogleAuthServiceTests()
    {
        _service = new GoogleAuthService(_verifier, _userService, _identities, _refreshTokens, _authService,
            new FakeTimeProvider(Now), new PassThroughUnitOfWork());
    }

    private void GivenProfile(GoogleProfile profile) => _verifier.VerifyAsync("google-id-token", Arg.Any<CancellationToken>()).Returns(profile);

    private void GivenNotLinkedYet()
        => _identities.FindByProviderAndProviderUserIdAsync(Arg.Any<AuthProvider>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((UserIdentity?)null);

    private UserIdentity SavedIdentity()
    {
        var call = _identities.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IUserIdentityRepository.Add));
        return (UserIdentity)call.GetArguments()[0]!;
    }

    private void GivenEmailOwnedBy(long id) => _userService.FindIdByEmailAsync("ayse@example.com", Arg.Any<CancellationToken>()).Returns(id);

    private void GivenNoGoogleIdentityOnUser()
        => _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.GOOGLE, Arg.Any<CancellationToken>()).Returns((UserIdentity?)null);

    private async Task AssertNothingCreatedAsync()
    {
        _identities.DidNotReceiveWithAnyArgs().Add(default!);
        await _userService.DidNotReceiveWithAnyArgs().CreateUserAsync(default!, default, default!, default);
    }

    [Fact]
    public async Task Login_googleAccountAlreadyLinked_logsInThatUserAndRecordsLogin()
    {
        GivenProfile(Profile);
        var linked = UserIdentity.External(UserId, AuthProvider.GOOGLE, "google-sub-1");
        _identities.FindByProviderAndProviderUserIdAsync(AuthProvider.GOOGLE, "google-sub-1", Arg.Any<CancellationToken>()).Returns(linked);
        _authService.IssueSessionAsync(UserId, Arg.Any<CancellationToken>()).Returns(Session);

        var session = await _service.LoginAsync(Request);

        // silinme kontrolü oturumdan ÖNCE
        session.Should().Be(Session);
        linked.LastLoginAt.Should().Be(Now);
        Received.InOrder(() =>
        {
            _authService.RejectIfPendingDeletionAsync(UserId, Arg.Any<CancellationToken>());
            _authService.IssueSessionAsync(UserId, Arg.Any<CancellationToken>());
        });
        await _userService.DidNotReceiveWithAnyArgs().CreateUserAsync(default!, default, default!, default);
    }

    [Fact]
    public async Task Login_unlinkedAndGoogleEmailNotVerified_isRejectedAndCreatesNothing()
    {
        GivenProfile(new GoogleProfile("google-sub-1", "ayse@example.com", false, "Ayşe", null));
        GivenNotLinkedYet();

        var act = () => _service.LoginAsync(Request);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
        await AssertNothingCreatedAsync();
    }

    [Fact]
    public async Task Login_noAccountWithThatEmail_createsVerifiedGoogleUserWithoutPassword()
    {
        GivenProfile(Profile);
        GivenNotLinkedYet();
        _userService.FindIdByEmailAsync("ayse@example.com", Arg.Any<CancellationToken>()).Returns((long?)null);
        _userService.CreateUserAsync("Ayşe", "Yılmaz", "ayse@example.com", Arg.Any<CancellationToken>()).Returns(new CreatedUser(UserId, "ayse@example.com"));
        _authService.IssueSessionAsync(UserId, Arg.Any<CancellationToken>()).Returns(Session);

        var session = await _service.LoginAsync(Request);

        // email Google'ın güvencesiyle doğrulanmış başlar, şifre kimliği YOK
        session.Should().Be(Session);
        await _userService.Received(1).MarkEmailVerifiedAsync(UserId, Arg.Any<CancellationToken>());
        var identity = SavedIdentity();
        identity.Provider.Should().Be(AuthProvider.GOOGLE);
        identity.ProviderUserId.Should().Be("google-sub-1");
        identity.UserId.Should().Be(UserId);
        identity.PasswordHash.Should().BeNull();
    }

    [Fact]
    public async Task Login_localAccountWithVerifiedEmail_justLinksGoogleAndKeepsPassword()
    {
        GivenProfile(Profile);
        GivenNotLinkedYet();
        GivenEmailOwnedBy(UserId);
        GivenNoGoogleIdentityOnUser();
        _userService.FindEmailStatusAsync(UserId, Arg.Any<CancellationToken>()).Returns(new EmailStatus("ayse@example.com", true));
        _authService.IssueSessionAsync(UserId, Arg.Any<CancellationToken>()).Returns(Session);

        await _service.LoginAsync(Request);

        SavedIdentity().Provider.Should().Be(AuthProvider.GOOGLE);
        await _identities.DidNotReceiveWithAnyArgs().DeleteByUserIdAndProviderAsync(default, default, default);
        await _refreshTokens.DidNotReceiveWithAnyArgs().RevokeAllForUserAsync(default, default);
        await _userService.DidNotReceiveWithAnyArgs().CreateUserAsync(default!, default, default!, default);
        await _userService.DidNotReceiveWithAnyArgs().UpdateProfileAsync(default, default!, default);   // doğrulanmış hesabın profiline dokunulmaz
    }

    [Fact]
    public async Task Login_localAccountWithUnverifiedEmail_dropsItsPasswordRevokesSessionsAndClaimsAccount()
    {
        // kayıt doğrulanmamış = şifreyi saldırgan koymuş olabilir (pre-hijacking)
        GivenProfile(Profile);
        GivenNotLinkedYet();
        GivenEmailOwnedBy(UserId);
        GivenNoGoogleIdentityOnUser();
        _userService.FindEmailStatusAsync(UserId, Arg.Any<CancellationToken>()).Returns(new EmailStatus("ayse@example.com", false));
        _authService.IssueSessionAsync(UserId, Arg.Any<CancellationToken>()).Returns(Session);

        await _service.LoginAsync(Request);

        await _identities.Received(1).DeleteByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>());
        await _refreshTokens.Received(1).RevokeAllForUserAsync(UserId, Arg.Any<CancellationToken>());
        await _userService.Received(1).MarkEmailVerifiedAsync(UserId, Arg.Any<CancellationToken>());
        SavedIdentity().Provider.Should().Be(AuthProvider.GOOGLE);
        // Kayıt eden kişinin girdiği profil verisi sıfırlanır: ad Google'dan, telefon ve doğum tarihi boş
        await _userService.Received(1).UpdateProfileAsync(UserId, new ProfileUpdate(
            new ProfileUpdate.Change<string?>("Ayşe"), new ProfileUpdate.Change<string?>("Yılmaz"),
            new ProfileUpdate.Change<string?>(null), new ProfileUpdate.Change<DateOnly?>(null)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Login_unverifiedTakeover_doesNotTouchDeletedAt_javaParity()
    {
        // Karar #10: Java takeover'da silinme isteğini (deleted_at) temizlemez; parite korunur
        GivenProfile(Profile);
        GivenNotLinkedYet();
        GivenEmailOwnedBy(UserId);
        GivenNoGoogleIdentityOnUser();
        _userService.FindEmailStatusAsync(UserId, Arg.Any<CancellationToken>()).Returns(new EmailStatus("ayse@example.com", false));
        _authService.IssueSessionAsync(UserId, Arg.Any<CancellationToken>()).Returns(Session);

        await _service.LoginAsync(Request);

        await _userService.DidNotReceiveWithAnyArgs().RestoreAsync(default, default);
    }

    [Fact]
    public async Task Login_accountAlreadyHasADifferentGoogleIdentity_isRejectedWithoutChanges()
    {
        // aynı email'li hesaba başka bir Google kimliği bağlı
        GivenProfile(Profile);
        GivenNotLinkedYet();
        GivenEmailOwnedBy(UserId);
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.GOOGLE, Arg.Any<CancellationToken>())
            .Returns(UserIdentity.External(UserId, AuthProvider.GOOGLE, "baska-sub"));

        var act = () => _service.LoginAsync(Request);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
        _identities.DidNotReceiveWithAnyArgs().Add(default!);
        await _identities.DidNotReceiveWithAnyArgs().DeleteByUserIdAndProviderAsync(default, default, default);
    }

    [Fact]
    public async Task Login_accountPendingDeletion_throwsAndIssuesNoSession()
    {
        GivenProfile(Profile);
        var linked = UserIdentity.External(UserId, AuthProvider.GOOGLE, "google-sub-1");
        _identities.FindByProviderAndProviderUserIdAsync(Arg.Any<AuthProvider>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(linked);
        _authService.RejectIfPendingDeletionAsync(UserId, Arg.Any<CancellationToken>())
            .Throws(new AccountPendingDeletionException(Now.AddDays(20)));

        var act = () => _service.LoginAsync(Request);

        await act.Should().ThrowAsync<AccountPendingDeletionException>();
        await _authService.DidNotReceiveWithAnyArgs().IssueSessionAsync(default, default);
    }

    [Fact]
    public async Task Restore_linkedGoogleAccount_restoresThatUser()
    {
        GivenProfile(Profile);
        _identities.FindByProviderAndProviderUserIdAsync(AuthProvider.GOOGLE, "google-sub-1", Arg.Any<CancellationToken>())
            .Returns(UserIdentity.External(UserId, AuthProvider.GOOGLE, "google-sub-1"));

        await _service.RestoreAsync(Request);

        await _authService.Received(1).RestorePendingAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_googleAccountNotLinkedToAnyUser_isRejected()
    {
        GivenProfile(Profile);
        GivenNotLinkedYet();

        var act = () => _service.RestoreAsync(Request);

        await act.Should().ThrowAsync<GoogleTokenInvalidException>();
        await _authService.DidNotReceiveWithAnyArgs().RestorePendingAsync(default, default);
    }
}
