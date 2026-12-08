using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Web;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace FinSight.UnitTests.Auth;

// OWASP A09: güvenlik olayları loglanır, ama e-posta/şifre/token asla loga girmez
public class AuthAuditLogTests
{
    private const long UserId = 2;
    private const string Email = "mehmet@example.com";
    private const string Password = "cok-uzun-bir-sifre-123";
    private const string Hash = "$2a$10$fake-hash-for-test";

    private readonly IUserService _userService = Substitute.For<IUserService>();
    private readonly IUserIdentityRepository _identities = Substitute.For<IUserIdentityRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly CapturingLogger _log = new();
    private readonly AuthService _authService;

    public AuthAuditLogTests()
    {
        _authService = new AuthService(_userService, _identities, _hasher, new FakeTimeProvider(DateTimeOffset.Parse("2026-12-05T12:00:00Z")),
            Substitute.For<IJwtService>(), Substitute.For<IEmailVerificationService>(), Substitute.For<IDomainEvents>(),
            new AccountDeletionPolicy(TimeSpan.FromDays(30)), Substitute.For<IRefreshTokenService>(), Substitute.For<IGoogleIdTokenVerifier>(),
            new PassThroughUnitOfWork(), Substitute.For<IRefreshTokenRepository>(), _log);
    }

    [Fact]
    public async Task Login_wrongPassword_logsWarningWithoutEmailOrPassword()
    {
        _userService.FindIdByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(UserId);
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns(UserIdentity.Local(UserId, Hash));
        _hasher.Verify("yanlis-sifre-123456", Hash).Returns(false);

        var act = () => _authService.LoginAsync(new LoginRequest(Email, "yanlis-sifre-123456"));

        await act.Should().ThrowAsync<BadCredentialsException>();
        var entry = _log.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().Contain("Login failed");
        entry.Message.Should().NotContain(Email).And.NotContain("yanlis-sifre");
    }

    [Fact]
    public async Task ChangePassword_wrongCurrentPassword_logsReauthFailureWithUserId()
    {
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns(UserIdentity.Local(UserId, Hash));
        _hasher.Verify("yanlis-sifre-123456", Hash).Returns(false);

        var act = () => _authService.ChangePasswordAsync(UserId, new ChangePasswordRequest("yanlis-sifre-123456", null, "yeni-cok-uzun-sifre-456"));

        await act.Should().ThrowAsync<InvalidCurrentPasswordException>();
        var entry = _log.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().Contain($"userId={UserId}").And.NotContain("yanlis-sifre").And.NotContain("yeni-cok");
    }

    [Fact]
    public async Task ChangePassword_success_logsInformationWithUserIdOnly()
    {
        _identities.FindByUserIdAndProviderAsync(UserId, AuthProvider.LOCAL, Arg.Any<CancellationToken>()).Returns(UserIdentity.Local(UserId, Hash));
        _hasher.Verify(Password, Hash).Returns(true);
        _hasher.Hash("yeni-cok-uzun-sifre-456").Returns("new-hash");

        await _authService.ChangePasswordAsync(UserId, new ChangePasswordRequest(Password, null, "yeni-cok-uzun-sifre-456"));

        var entry = _log.Entries.Should().ContainSingle().Subject;
        entry.Level.Should().Be(LogLevel.Information);
        entry.Message.Should().Contain($"userId={UserId}").And.NotContain(Password).And.NotContain("yeni-cok").And.NotContain("new-hash");
    }

    private sealed class CapturingLogger : ILogger<AuthService>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
