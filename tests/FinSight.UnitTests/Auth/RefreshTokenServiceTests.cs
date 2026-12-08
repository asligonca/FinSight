using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Entities;
using FinSight.Modules.Auth.Repositories;
using FinSight.Modules.Auth.Security;
using FinSight.Modules.Auth.Services;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Services;
using FinSight.SharedKernel.Configuration;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace FinSight.UnitTests.Auth;

// Java RefreshTokenServiceTest
public class RefreshTokenServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-07T12:00:00Z");
    private static readonly TimeSpan Ttl = TimeSpan.FromDays(14);
    private static readonly TimeSpan AbsoluteTtl = TimeSpan.FromDays(30);
    private const long UserId = 1;
    private static readonly Guid Family = Guid.Parse("00000000-0000-0000-0000-000000000001");

    private readonly IRefreshTokenRepository _repository = Substitute.For<IRefreshTokenRepository>();
    private readonly IVerificationTokenGenerator _generator = Substitute.For<IVerificationTokenGenerator>();
    private readonly IUserService _userService = Substitute.For<IUserService>();
    private readonly RefreshTokenService _service;

    public RefreshTokenServiceTests()
    {
        _service = new RefreshTokenService(_repository, _generator, _userService, new PassThroughUnitOfWork(),
            new FakeTimeProvider(Now), new RefreshTokenOptions { Ttl = Ttl, AbsoluteTtl = AbsoluteTtl },
            NullLogger<RefreshTokenService>.Instance);
        // Atomik UPDATE varsayılan olarak başarılı (1 satır)
        _repository.MarkUsedIfUnusedAsync(Arg.Any<long>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(1);
    }

    private void GivenGeneratedToken()
    {
        _generator.Generate().Returns("new-raw");
        _generator.Hash("new-raw").Returns("hash-new");
    }

    private RefreshToken StoredToken(DateTimeOffset expiresAt, DateTimeOffset familyExpiresAt)
    {
        var token = RefreshToken.Issue(UserId, Family, "hash-old", expiresAt, familyExpiresAt);
        _generator.Hash("old-raw").Returns("hash-old");
        _repository.FindByTokenHashAsync("hash-old", Arg.Any<CancellationToken>()).Returns(token);
        return token;
    }

    private RefreshToken ActiveToken() => StoredToken(Now.AddDays(5), Now.AddDays(20));

    private void GivenUser(bool verified, DateTimeOffset? deletionRequestedAt = null)
    {
        _userService.FindEmailStatusAsync(UserId, Arg.Any<CancellationToken>()).Returns(new EmailStatus("a@example.com", verified));
        _userService.FindDeletionRequestedAtAsync(UserId, Arg.Any<CancellationToken>()).Returns(deletionRequestedAt);
    }

    private RefreshToken SavedToken()
    {
        var call = _repository.ReceivedCalls().Single(c => c.GetMethodInfo().Name == nameof(IRefreshTokenRepository.Add));
        return (RefreshToken)call.GetArguments()[0]!;
    }

    // ---------- StartSession ----------

    [Fact]
    public async Task StartSession_savesHashedTokenWithSlidingAndAbsoluteExpiry()
    {
        GivenGeneratedToken();

        var issued = await _service.StartSessionAsync(UserId);

        // ham token döner, DB'ye sadece hash gider
        issued.RawToken.Should().Be("new-raw");
        issued.ExpiresAt.Should().Be(Now + Ttl);
        var saved = SavedToken();
        saved.TokenHash.Should().Be("hash-new");
        saved.UserId.Should().Be(UserId);
        saved.FamilyExpiresAt.Should().Be(Now + AbsoluteTtl);
    }

    // ---------- Rotate ----------

    [Fact]
    public async Task Rotate_activeToken_marksOldUsedAndIssuesNewOneInSameFamily()
    {
        var old = ActiveToken();
        GivenGeneratedToken();
        GivenUser(verified: true);

        var result = (await _service.RotateAsync("old-raw")).Session;

        old.IsUsed.Should().BeTrue();
        result.Should().NotBeNull();
        result!.UserId.Should().Be(UserId);
        result.EmailVerified.Should().BeTrue();
        result.RefreshToken.RawToken.Should().Be("new-raw");
        var saved = SavedToken();
        saved.FamilyId.Should().Be(Family);
        saved.FamilyExpiresAt.Should().Be(old.FamilyExpiresAt); // mutlak süre UZAMAZ
        // Java hatası #3: kullanıldı işareti atomik UPDATE ile yazılır
        await _repository.Received(1).MarkUsedIfUnusedAsync(old.Id, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rotate_nearAbsoluteLimit_newTokenExpiryIsCappedAtFamilyLimit()
    {
        // ailenin mutlak süresine 3 gün kaldı, kayan süre 14 gün olurdu
        var familyLimit = Now.AddDays(3);
        StoredToken(Now.AddDays(2), familyLimit);
        GivenGeneratedToken();
        GivenUser(verified: false);

        var result = (await _service.RotateAsync("old-raw")).Session;

        result!.RefreshToken.ExpiresAt.Should().Be(familyLimit);
        result.EmailVerified.Should().BeFalse();
    }

    [Fact]
    public async Task Rotate_blankOrNullToken_returnsNullWithoutTouchingDb()
    {
        (await _service.RotateAsync(null)).Should().Be(RotationResult.Invalid);
        (await _service.RotateAsync("  ")).Should().Be(RotationResult.Invalid);

        await _repository.DidNotReceiveWithAnyArgs().FindByTokenHashAsync(default!, default);
    }

    [Fact]
    public async Task Rotate_unknownToken_returnsNull()
    {
        _generator.Hash("old-raw").Returns("hash-old");
        _repository.FindByTokenHashAsync("hash-old", Arg.Any<CancellationToken>()).Returns((RefreshToken?)null);

        (await _service.RotateAsync("old-raw")).Should().Be(RotationResult.Invalid);
        _repository.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task Rotate_alreadyUsedToken_revokesWholeFamilyAndReturnsNull()
    {
        // reuse = çalıntı şüphesi
        var old = ActiveToken();
        old.MarkUsed(Now.AddSeconds(-30));

        var result = await _service.RotateAsync("old-raw");

        result.Should().Be(RotationResult.Invalid);   // yarış kaybı DEĞİL: gerçek yeniden kullanım, istemci cookie'si temizlenmeli
        await _repository.Received(1).RevokeFamilyAsync(Family, Now, Arg.Any<CancellationToken>());
        _repository.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task Rotate_expiredToken_returnsNullAndIssuesNothing()
    {
        StoredToken(Now.AddSeconds(-1), Now.AddDays(10));

        (await _service.RotateAsync("old-raw")).Should().Be(RotationResult.Invalid);
        _repository.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task Rotate_familyAbsoluteLimitPassed_returnsNull()
    {
        StoredToken(Now.AddDays(5), Now.AddSeconds(-1));

        (await _service.RotateAsync("old-raw")).Should().Be(RotationResult.Invalid);
    }

    [Fact]
    public async Task Rotate_revokedToken_returnsNull()
    {
        var old = ActiveToken();
        typeof(RefreshToken).GetProperty(nameof(RefreshToken.RevokedAt))!.SetValue(old, Now.AddSeconds(-5));

        (await _service.RotateAsync("old-raw")).Should().Be(RotationResult.Invalid);
        _repository.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task Rotate_userPendingDeletion_revokesFamilyAndReturnsNull()
    {
        ActiveToken();
        GivenUser(verified: true, deletionRequestedAt: Now.AddSeconds(-60));

        (await _service.RotateAsync("old-raw")).Should().Be(RotationResult.Invalid);
        await _repository.Received(1).RevokeFamilyAsync(Family, Now, Arg.Any<CancellationToken>());
        _repository.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task Rotate_userNoLongerExists_revokesFamilyAndReturnsNull()
    {
        ActiveToken();
        _userService.FindEmailStatusAsync(UserId, Arg.Any<CancellationToken>()).Returns((EmailStatus?)null);

        (await _service.RotateAsync("old-raw")).Should().Be(RotationResult.Invalid);
        await _repository.Received(1).RevokeFamilyAsync(Family, Now, Arg.Any<CancellationToken>());
    }

    // ---------- C# ek: Java hatası #3 (refresh yarışı) ----------

    [Fact]
    public async Task Rotate_lostTheAtomicUpdateRace_returnsLostRaceWithoutRevokingFamilyOrIssuing()
    {
        ActiveToken();
        GivenGeneratedToken();
        GivenUser(verified: true);
        _repository.MarkUsedIfUnusedAsync(Arg.Any<long>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(0);

        (await _service.RotateAsync("old-raw")).Should().Be(RotationResult.LostRace);

        // çift istek çalıntı sayılmaz: aile iptal edilmez, yeni token çıkmaz
        await _repository.DidNotReceiveWithAnyArgs().RevokeFamilyAsync(default, default, default);
        _repository.DidNotReceiveWithAnyArgs().Add(default!);
    }

    // ---------- Revoke ----------

    [Fact]
    public async Task RevokeSession_knownToken_revokesItsFamily()
    {
        ActiveToken();

        await _service.RevokeSessionAsync("old-raw");

        await _repository.Received(1).RevokeFamilyAsync(Family, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokeSession_unknownOrMissingToken_doesNothing()
    {
        _generator.Hash("unknown").Returns("hash-unknown");
        _repository.FindByTokenHashAsync("hash-unknown", Arg.Any<CancellationToken>()).Returns((RefreshToken?)null);

        await _service.RevokeSessionAsync("unknown");
        await _service.RevokeSessionAsync(null);

        await _repository.DidNotReceiveWithAnyArgs().RevokeFamilyAsync(default, default, default);
    }

    [Fact]
    public async Task RevokeAllForUser_revokesEverySessionOfThatUser()
    {
        await _service.RevokeAllForUserAsync(UserId);

        await _repository.Received(1).RevokeAllForUserAsync(UserId, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PurgeExpired_deletesExpiredTokensAsOfNow()
    {
        _repository.DeleteExpiredAsync(Now, Arg.Any<CancellationToken>()).Returns(4);

        (await _service.PurgeExpiredAsync()).Should().Be(4);
    }
}
