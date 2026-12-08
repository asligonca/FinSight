using System.Net;
using System.Text;
using FinSight.Modules.Auth.Exceptions;
using FinSight.Modules.Auth.Security;
using FinSight.UnitTests.Support;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Time.Testing;
using static FinSight.UnitTests.Support.GoogleTestTokens;

namespace FinSight.UnitTests.Auth;

public class HttpGoogleSigningKeySourceTests
{
    private const string Uri = "https://www.googleapis.com/oauth2/v3/certs";

    private sealed class StubHandler : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Respond { get; set; } = () => new HttpResponseMessage(HttpStatusCode.OK);

        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            request.RequestUri!.ToString().Should().Be(Uri);
            return Task.FromResult(Respond());
        }
    }

    private static string Jwk(RsaSecurityKey key, string use = "sig", string kty = "RSA")
    {
        var p = key.Rsa.ExportParameters(false);
        return $"{{\"kty\":\"{kty}\",\"kid\":\"{key.KeyId}\",\"use\":\"{use}\",\"alg\":\"RS256\","
               + $"\"n\":\"{Base64UrlEncoder.Encode(p.Modulus)}\",\"e\":\"{Base64UrlEncoder.Encode(p.Exponent)}\"}}";
    }

    private static HttpResponseMessage Json(params string[] jwks)
        => new(HttpStatusCode.OK) { Content = new StringContent("{\"keys\":[" + string.Join(",", jwks) + "]}", Encoding.UTF8, "application/json") };

    private readonly FakeTimeProvider _clock = TestClock.Create();
    private readonly StubHandler _handler = new();
    private readonly RsaSecurityKey _key1 = NewKey("kid-1");
    private readonly RsaSecurityKey _key2 = NewKey("kid-2");

    private HttpGoogleSigningKeySource Source() => new(new HttpClient(_handler), Uri, _clock);

    [Fact]
    public async Task GetSigningKeys_returnsTheKeyWithTheRequestedKid()
    {
        _handler.Respond = () => Json(Jwk(_key1), Jwk(_key2));

        var keys = await Source().GetSigningKeysAsync("kid-2", default);

        keys.Should().ContainSingle().Which.KeyId.Should().Be("kid-2");
    }

    [Fact]
    public async Task GetSigningKeys_withoutKid_returnsAllRsaSigningKeys()
    {
        _handler.Respond = () => Json(Jwk(_key1), Jwk(_key2), Jwk(NewKey("enc"), use: "enc"), "{\"kty\":\"EC\",\"kid\":\"ec\",\"use\":\"sig\",\"crv\":\"P-256\",\"x\":\"AQ\",\"y\":\"AQ\"}");

        var keys = await Source().GetSigningKeysAsync(null, default);

        keys.Select(k => k.KeyId).Should().BeEquivalentTo(["kid-1", "kid-2"]);
    }

    [Fact]
    public async Task GetSigningKeys_cachesFor15Minutes_thenRefetches()
    {
        _handler.Respond = () => Json(Jwk(_key1));
        var source = Source();

        await source.GetSigningKeysAsync("kid-1", default);
        _clock.Advance(TimeSpan.FromMinutes(14));
        await source.GetSigningKeysAsync("kid-1", default);
        _handler.Calls.Should().Be(1);

        _clock.Advance(TimeSpan.FromMinutes(2));
        await source.GetSigningKeysAsync("kid-1", default);
        _handler.Calls.Should().Be(2);
    }

    [Fact]
    public async Task GetSigningKeys_unknownKid_refetchesOnceToPickUpRotatedKeys()
    {
        _handler.Respond = () => Json(Jwk(_key1));
        var source = Source();
        await source.GetSigningKeysAsync("kid-1", default);

        // Google anahtarı döndürdü; yeni kid'li token geldi
        _clock.Advance(TimeSpan.FromMinutes(2));
        _handler.Respond = () => Json(Jwk(_key1), Jwk(_key2));
        var keys = await source.GetSigningKeysAsync("kid-2", default);

        keys.Should().ContainSingle().Which.KeyId.Should().Be("kid-2");
        _handler.Calls.Should().Be(2);
    }

    [Fact]
    public async Task GetSigningKeys_unknownKidFlood_isRateLimitedToOneFetchPerMinute()
    {
        _handler.Respond = () => Json(Jwk(_key1));
        var source = Source();
        await source.GetSigningKeysAsync("kid-1", default);   // 1. çekme

        // Sahte kid'li token'lar Google'a istek yağdıramaz
        for (var i = 0; i < 5; i++)
        {
            (await source.GetSigningKeysAsync($"fake-{i}", default)).Should().BeEmpty();
        }
        _handler.Calls.Should().Be(1);

        _clock.Advance(TimeSpan.FromSeconds(61));
        await source.GetSigningKeysAsync("fake-x", default);
        _handler.Calls.Should().Be(2);
    }

    [Fact]
    public async Task GetSigningKeys_fetchFailureWithoutCache_throwsUnavailable()
    {
        _handler.Respond = () => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var act = () => Source().GetSigningKeysAsync("kid-1", default);

        await act.Should().ThrowAsync<SigningKeysUnavailableException>();
    }

    [Fact]
    public async Task GetSigningKeys_garbageResponseWithoutCache_throwsUnavailable()
    {
        _handler.Respond = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>not json</html>") };

        var act = () => Source().GetSigningKeysAsync("kid-1", default);

        await act.Should().ThrowAsync<SigningKeysUnavailableException>();
    }

    [Fact]
    public async Task GetSigningKeys_networkErrorWithoutCache_throwsUnavailable()
    {
        _handler.Respond = () => throw new HttpRequestException("connection refused");

        var act = () => Source().GetSigningKeysAsync("kid-1", default);

        await act.Should().ThrowAsync<SigningKeysUnavailableException>();
    }

    [Fact]
    public async Task GetSigningKeys_fetchFailureWithCache_keepsServingStaleKeys_andRetriesAfterAMinute()
    {
        _handler.Respond = () => Json(Jwk(_key1));
        var source = Source();
        await source.GetSigningKeysAsync("kid-1", default);

        // Önbellek süresi doldu ve Google erişilemez: eski anahtarlarla devam (kesinti toleransı)
        _clock.Advance(TimeSpan.FromMinutes(20));
        _handler.Respond = () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        (await source.GetSigningKeysAsync("kid-1", default)).Should().ContainSingle();
        _handler.Calls.Should().Be(2);

        // Hemen yeniden denenmez
        (await source.GetSigningKeysAsync("kid-1", default)).Should().ContainSingle();
        _handler.Calls.Should().Be(2);

        // Bir dakika sonra yeniden dener ve düzelmişse yeni kümeyi alır
        _clock.Advance(TimeSpan.FromSeconds(61));
        _handler.Respond = () => Json(Jwk(_key2));
        (await source.GetSigningKeysAsync("kid-2", default)).Should().ContainSingle().Which.KeyId.Should().Be("kid-2");
        _handler.Calls.Should().Be(3);
    }

    [Fact]
    public async Task EndToEnd_verifierWithHttpKeySource_acceptsTokenSignedByTheKeyInTheJwks_andRejectsOthers()
    {
        var googleKey = NewKey();
        _handler.Respond = () => Json(Jwk(googleKey));
        var now = DateTimeOffset.Parse("2026-12-07T12:00:00Z");
        var verifier = new GoogleIdTokenVerifier(ClientId, Source(), TestClock.Create(now));

        var profile = await verifier.VerifyAsync(Sign(ValidClaims(now), googleKey));

        profile.Email.Should().Be("ayse@example.com");
        var forged = () => verifier.VerifyAsync(Sign(ValidClaims(now), NewKey(KeyId)));
        await forged.Should().ThrowAsync<GoogleTokenInvalidException>();
    }
}
