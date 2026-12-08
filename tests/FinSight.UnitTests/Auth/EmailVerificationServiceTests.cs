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
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Persistence;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace FinSight.UnitTests.Auth;

// Java EmailVerificationServiceTest
public class EmailVerificationServiceTests
{
    private static readonly DateTimeOffset FixedNow = DateTimeOffset.Parse("2026-12-05T12:00:00Z");
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(60);
    private const long UserId = 1;
    private const string Email = "ayse@example.com";
    private const string RawToken = "raw-token";
    private const string TokenHash = "hashed-token";

    private readonly IEmailVerificationTokenRepository _tokens = Substitute.For<IEmailVerificationTokenRepository>();
    private readonly IVerificationTokenGenerator _generator = Substitute.For<IVerificationTokenGenerator>();
    private readonly IUserService _userService = Substitute.For<IUserService>();
    private readonly IDomainEvents _events = Substitute.For<IDomainEvents>();
    private readonly EmailVerificationService _service;
    private VerificationEmailRequested? _raised;

    public EmailVerificationServiceTests()
    {
        _service = new EmailVerificationService(_tokens, _generator, _userService, _events, new PassThroughUnitOfWork(),
            new FakeTimeProvider(FixedNow), new EmailVerificationOptions { TokenTtl = Ttl, ResendCooldown = Cooldown });
        _events.When(e => e.Raise(Arg.Any<VerificationEmailRequested>())).Do(c => _raised = c.Arg<VerificationEmailRequested>());
    }

    private void GivenGeneratedToken()
    {
        _generator.Generate().Returns(RawToken);
        _generator.Hash(RawToken).Returns(TokenHash);
    }

    private EmailVerificationToken Saved()
    {
        var call = _tokens.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IEmailVerificationTokenRepository.Add));
        return (EmailVerificationToken)call.GetArguments()[0]!;
    }

    private void GivenStatus(EmailStatus? status) => _userService.FindEmailStatusAsync(UserId, Arg.Any<CancellationToken>()).Returns(status);

    private VerificationEmailRequested RaisedEvent()
    {
        _events.Received(1).Raise(Arg.Any<VerificationEmailRequested>());
        return _raised!;
    }

    private static void SetCreatedAt(EmailVerificationToken token, DateTimeOffset createdAt)
        // created_at'i SaveChanges interceptor'ı yazar; unit testte elle veriyoruz (Java ReflectionTestUtils)
        => typeof(EmailVerificationToken).GetProperty(nameof(EmailVerificationToken.CreatedAt))!.SetValue(token, createdAt);

    [Fact]
    public async Task IssueToken_returnsRawTokenAndSavesHashWithExpiry()
    {
        GivenGeneratedToken();

        var result = await _service.IssueTokenAsync(UserId, Email);

        var saved = Saved();
        result.Should().Be(RawToken);               // dışarı HAM token çıkıyor
        saved.TokenHash.Should().Be(TokenHash);      // DB'ye HASH gidiyor
        saved.UserId.Should().Be(UserId);
        saved.Email.Should().Be(Email);
        // Beklenen değer elle yazıldı: 12:00 + 24 saat = ertesi gün 12:00
        saved.ExpiresAt.Should().Be(DateTimeOffset.Parse("2026-12-06T12:00:00Z"));
        saved.IsUsed.Should().BeFalse();
    }

    [Fact]
    public async Task IssueToken_deletesUnusedTokensBeforeSaving()
    {
        GivenGeneratedToken();

        await _service.IssueTokenAsync(UserId, Email);

        // sıra önemli (Ders 45)
        Received.InOrder(() =>
        {
            _tokens.DeleteUnusedByUserIdAsync(UserId, Arg.Any<CancellationToken>());
            _tokens.Add(Arg.Any<EmailVerificationToken>());
        });
    }

    // ---------- Verify ----------

    private static EmailVerificationToken UsableToken() => UsableTokenFor(Email);

    private static EmailVerificationToken UsableTokenFor(string email)
        => EmailVerificationToken.Issue(UserId, email, TokenHash, DateTimeOffset.Parse("2026-12-06T12:00:00Z"));

    private void GivenTokenFound(EmailVerificationToken token)
    {
        _generator.Hash(RawToken).Returns(TokenHash);
        _tokens.FindByTokenHashAsync(TokenHash, Arg.Any<CancellationToken>()).Returns(token);
        _tokens.FindUserIdByTokenHashAsync(TokenHash, Arg.Any<CancellationToken>()).Returns(token.UserId);
    }

    [Fact]
    public async Task Verify_takesTheUsersVerificationLockBeforeReadingTheTrackedToken()
    {
        GivenTokenFound(UsableToken());
        GivenStatus(new EmailStatus(Email, false));

        await _service.VerifyAsync(RawToken);

        Received.InOrder(() =>
        {
            _tokens.FindUserIdByTokenHashAsync(TokenHash, Arg.Any<CancellationToken>());
            _tokens.LockUserAsync(UserId, Arg.Any<CancellationToken>());
            _tokens.FindByTokenHashAsync(TokenHash, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Verify_unknownToken_takesNoLock()
    {
        _generator.Hash(RawToken).Returns(TokenHash);

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
        await _tokens.DidNotReceiveWithAnyArgs().LockUserAsync(default, default);
    }

    [Fact]
    public async Task Verify_concurrencyConflictOnSave_isInvalidNotAnException()
    {
        GivenTokenFound(UsableToken());
        GivenStatus(new EmailStatus(Email, false));
        _userService.MarkEmailVerifiedAsync(UserId, Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException("0 satır"));

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
    }

    [Fact]
    public async Task Verify_validToken_marksTokenUsedAndVerifiesUser()
    {
        var token = UsableToken();
        GivenTokenFound(token);
        GivenStatus(new EmailStatus(Email, false));

        var result = await _service.VerifyAsync(RawToken);

        result.Should().Be(EmailVerificationResult.VERIFIED);
        token.IsUsed.Should().BeTrue();
        token.UsedAt.Should().Be(FixedNow);
        await _userService.Received(1).MarkEmailVerifiedAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Verify_userAlreadyVerified_returnsAlreadyVerifiedAndConsumesToken()
    {
        var token = UsableToken();
        GivenTokenFound(token);
        GivenStatus(new EmailStatus(Email, true));

        var result = await _service.VerifyAsync(RawToken);

        result.Should().Be(EmailVerificationResult.ALREADY_VERIFIED);
        token.IsUsed.Should().BeTrue();
        await _userService.DidNotReceiveWithAnyArgs().MarkEmailVerifiedAsync(default, default);
    }

    [Fact]
    public async Task Verify_tokenNotFound_returnsInvalid()
    {
        _generator.Hash(RawToken).Returns(TokenHash);
        _tokens.FindByTokenHashAsync(TokenHash, Arg.Any<CancellationToken>()).Returns((EmailVerificationToken?)null);

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
        await _userService.DidNotReceiveWithAnyArgs().MarkEmailVerifiedAsync(default, default);
    }

    [Fact]
    public async Task Verify_expiredToken_returnsInvalidAndDoesNotVerifyUser()
    {
        // son kullanma anı tam şimdi (now >= expiresAt → süresi dolmuş)
        var expired = EmailVerificationToken.Issue(UserId, Email, TokenHash, FixedNow);
        GivenTokenFound(expired);

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
        expired.IsUsed.Should().BeFalse();
        await _userService.DidNotReceiveWithAnyArgs().MarkEmailVerifiedAsync(default, default);
    }

    [Fact]
    public async Task Verify_alreadyUsedToken_returnsInvalid()
    {
        var used = UsableToken();
        used.MarkUsed(DateTimeOffset.Parse("2026-12-05T11:00:00Z"));
        GivenTokenFound(used);

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
        await _userService.DidNotReceiveWithAnyArgs().MarkEmailVerifiedAsync(default, default);
    }

    [Fact]
    public async Task Verify_emailChangedSinceIssue_returnsInvalid()
    {
        // token ayse@example.com için çıkarıldı, kullanıcı artık başka email'de
        var token = UsableToken();
        GivenTokenFound(token);
        GivenStatus(new EmailStatus("yeni@example.com", false));

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
        token.IsUsed.Should().BeFalse();
        await _userService.DidNotReceiveWithAnyArgs().MarkEmailVerifiedAsync(default, default);
    }

    [Fact]
    public async Task Verify_userNoLongerExists_returnsInvalid()
    {
        GivenTokenFound(UsableToken());
        GivenStatus(null);

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
        await _userService.DidNotReceiveWithAnyArgs().MarkEmailVerifiedAsync(default, default);
    }

    [Fact]
    public async Task Verify_blankToken_returnsInvalidWithoutTouchingRepository()
    {
        (await _service.VerifyAsync("   ")).Should().Be(EmailVerificationResult.INVALID);
        await _tokens.DidNotReceiveWithAnyArgs().FindByTokenHashAsync(default!, default);
    }

    // ---------- Resend ----------

    private void GivenUnverifiedUser() => GivenStatus(new EmailStatus(Email, false));

    [Fact]
    public async Task Resend_noPreviousToken_issuesTokenAndRaisesEvent()
    {
        GivenUnverifiedUser();
        _tokens.FindByUserIdAndUsedAtIsNullAsync(UserId, Arg.Any<CancellationToken>()).Returns((EmailVerificationToken?)null);
        GivenGeneratedToken();

        var result = await _service.ResendAsync(UserId);

        result.Should().Be(ResendResult.SENT);
        _tokens.Received(1).Add(Arg.Any<EmailVerificationToken>());
        var raised = RaisedEvent();
        raised.UserId.Should().Be(UserId);
        raised.Email.Should().Be(Email);
        raised.RawToken.Should().Be(RawToken);
        raised.Purpose.Should().Be(VerificationPurpose.REGISTRATION);
    }

    [Fact]
    public async Task Resend_takesPerUserAdvisoryLockBeforeCooldownCheck()
    {
        // Java hatası #4
        GivenUnverifiedUser();
        GivenGeneratedToken();

        await _service.ResendAsync(UserId);

        Received.InOrder(() =>
        {
            _tokens.LockUserAsync(UserId, Arg.Any<CancellationToken>());
            _tokens.FindByUserIdAndUsedAtIsNullAsync(UserId, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Resend_previousTokenOlderThanCooldown_issuesNewToken()
    {
        // 61 sn önce oluşturulmuş (bekleme 60 sn)
        GivenUnverifiedUser();
        var previous = UsableToken();
        SetCreatedAt(previous, DateTimeOffset.Parse("2026-12-05T11:58:59Z"));
        _tokens.FindByUserIdAndUsedAtIsNullAsync(UserId, Arg.Any<CancellationToken>()).Returns(previous);
        GivenGeneratedToken();

        (await _service.ResendAsync(UserId)).Should().Be(ResendResult.SENT);
        await _tokens.Received(1).DeleteUnusedByUserIdAsync(UserId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resend_previousTokenExactlyCooldownAgo_isAllowed()
    {
        // tam 60 sn önce (sınır dahil izinli: now >= created + cooldown)
        GivenUnverifiedUser();
        var previous = UsableToken();
        SetCreatedAt(previous, DateTimeOffset.Parse("2026-12-05T11:59:00Z"));
        _tokens.FindByUserIdAndUsedAtIsNullAsync(UserId, Arg.Any<CancellationToken>()).Returns(previous);
        GivenGeneratedToken();

        (await _service.ResendAsync(UserId)).Should().Be(ResendResult.SENT);
    }

    [Fact]
    public async Task Resend_previousTokenWithinCooldown_throwsTooSoonWithRemainingSeconds()
    {
        // 30 sn önce oluşturulmuş → 30 sn daha beklemeli (elle hesap: 11:59:30 + 60 sn = 12:00:30)
        GivenUnverifiedUser();
        var previous = UsableToken();
        SetCreatedAt(previous, DateTimeOffset.Parse("2026-12-05T11:59:30Z"));
        _tokens.FindByUserIdAndUsedAtIsNullAsync(UserId, Arg.Any<CancellationToken>()).Returns(previous);

        var act = () => _service.ResendAsync(UserId);

        var exception = (await act.Should().ThrowAsync<VerificationResendTooSoonException>()).Which;
        exception.Message.Should().Be("Doğrulama maili çok sık istendi");
        exception.RetryAfterSeconds.Should().Be(30L);

        // Bekleme içinde hiçbir şey silinmez, kaydedilmez, mail istenmez
        await _tokens.DidNotReceiveWithAnyArgs().DeleteUnusedByUserIdAsync(default, default);
        _tokens.DidNotReceiveWithAnyArgs().Add(default!);
        _events.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Resend_alreadyVerifiedUser_returnsAlreadyVerifiedAndSendsNothing()
    {
        GivenStatus(new EmailStatus(Email, true));

        (await _service.ResendAsync(UserId)).Should().Be(ResendResult.ALREADY_VERIFIED);
        _tokens.DidNotReceiveWithAnyArgs().Add(default!);
        _events.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Resend_userNotFound_throwsUserNotFound()
    {
        GivenStatus(null);

        var act = () => _service.ResendAsync(UserId);

        (await act.Should().ThrowAsync<UserNotFoundException>()).Which.Message.Should().Be("kullanıcı bulunamadı:1");
    }

    // ---------- Email değişikliği (pending_email) ----------

    [Fact]
    public async Task Verify_tokenForPendingEmail_confirmsChangeAndConsumesToken()
    {
        // doğrulanmış kullanıcı, yeni adres bekliyor, token yeni adres için çıkmış
        var token = UsableTokenFor("yeni@example.com");
        GivenTokenFound(token);
        GivenStatus(new EmailStatus(Email, true, "yeni@example.com"));
        _userService.ConfirmPendingEmailAsync(UserId, Arg.Any<CancellationToken>()).Returns(true);

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.VERIFIED);
        token.IsUsed.Should().BeTrue();
        await _userService.DidNotReceiveWithAnyArgs().MarkEmailVerifiedAsync(default, default);
    }

    [Fact]
    public async Task Verify_pendingEmailTakenMeanwhile_returnsInvalidAndKeepsTokenUnused()
    {
        var token = UsableTokenFor("yeni@example.com");
        GivenTokenFound(token);
        GivenStatus(new EmailStatus(Email, true, "yeni@example.com"));
        _userService.ConfirmPendingEmailAsync(UserId, Arg.Any<CancellationToken>()).Returns(false);

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
        token.IsUsed.Should().BeFalse();
    }

    [Fact]
    public async Task Verify_tokenMatchesNeitherCurrentNorPendingEmail_returnsInvalid()
    {
        // kullanıcı sonradan başka bir adres bekliyor, eski adresin token'ı artık geçersiz
        var token = UsableTokenFor("eski-bekleyen@example.com");
        GivenTokenFound(token);
        GivenStatus(new EmailStatus(Email, true, "yeni@example.com"));

        (await _service.VerifyAsync(RawToken)).Should().Be(EmailVerificationResult.INVALID);
        token.IsUsed.Should().BeFalse();
        await _userService.DidNotReceiveWithAnyArgs().ConfirmPendingEmailAsync(default, default);
    }

    [Fact]
    public async Task Resend_verifiedUserWithPendingEmail_sendsToPendingEmail()
    {
        GivenStatus(new EmailStatus(Email, true, "yeni@example.com"));
        _tokens.FindByUserIdAndUsedAtIsNullAsync(UserId, Arg.Any<CancellationToken>()).Returns((EmailVerificationToken?)null);
        GivenGeneratedToken();

        (await _service.ResendAsync(UserId)).Should().Be(ResendResult.SENT);

        var raised = RaisedEvent();
        raised.Email.Should().Be("yeni@example.com");
        raised.Purpose.Should().Be(VerificationPurpose.EMAIL_CHANGE);
    }

    [Fact]
    public async Task SendVerification_previousTokenWithinCooldown_throwsAndSendsNothing()
    {
        // email değiştirme isteği de bekleme süresine tabi (başkasının adresine mail yağdırılamaz)
        var previous = UsableTokenFor("yeni@example.com");
        SetCreatedAt(previous, FixedNow.AddSeconds(-10));
        _tokens.FindByUserIdAndUsedAtIsNullAsync(UserId, Arg.Any<CancellationToken>()).Returns(previous);

        var act = () => _service.SendVerificationAsync(UserId, "baska@example.com", VerificationPurpose.EMAIL_CHANGE);

        await act.Should().ThrowAsync<VerificationResendTooSoonException>();
        _events.ReceivedCalls().Should().BeEmpty();
    }
}
