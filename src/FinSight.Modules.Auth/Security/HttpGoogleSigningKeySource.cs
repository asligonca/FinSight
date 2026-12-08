using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;

namespace FinSight.Modules.Auth.Security;

// Google'ın JWKS adresinden (GOOGLE_JWK_SET_URI) imza anahtarlarını çeker ve önbellekler. Java NimbusJwtDecoder.withJwkSetUri'nin
// RemoteJWKSet davranışı: 15 dk önbellek, bilinmeyen kid gelince (anahtar döndürme) yeniden çekme, çekme hatasında eski kümeyle devam.
public sealed class HttpGoogleSigningKeySource : IGoogleSigningKeySource
{
    internal static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(15);

    // Bilinmeyen kid'li sahte token'larla Google'a istek yağdırılamasın: iki çekme arası en az bu kadar
    internal static readonly TimeSpan MinRefreshInterval = TimeSpan.FromSeconds(60);

    private readonly HttpClient _client;
    private readonly Uri _jwkSetUri;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private IReadOnlyList<JsonWebKey> _keys = [];
    private DateTimeOffset _fetchedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastAttempt = DateTimeOffset.MinValue;

    // HttpClient uzun ömürlü tek örnek olarak verilir (kaydı yapan SocketsHttpHandler.PooledConnectionLifetime ile DNS değişimini izler)
    public HttpGoogleSigningKeySource(HttpClient client, string jwkSetUri, TimeProvider clock, ILogger<HttpGoogleSigningKeySource>? logger = null)
    {
        _client = client;
        _jwkSetUri = new Uri(jwkSetUri, UriKind.Absolute);
        _clock = clock;
        _logger = logger ?? NullLogger<HttpGoogleSigningKeySource>.Instance;
    }

    public async Task<IReadOnlyList<SecurityKey>> GetSigningKeysAsync(string? keyId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var now = _clock.GetUtcNow();
            if (_keys.Count == 0 || now - _fetchedAt >= CacheLifetime)
            {
                await RefreshAsync(now, cancellationToken);
            }

            var selected = Select(keyId);
            if (selected.Count == 0 && keyId is not null && now - _lastAttempt >= MinRefreshInterval)
            {
                // Google anahtar döndürmüş olabilir
                await RefreshAsync(now, cancellationToken);
                selected = Select(keyId);
            }
            return selected;
        }
        finally
        {
            _lock.Release();
        }
    }

    private List<SecurityKey> Select(string? keyId)
        => _keys.Where(k => keyId is null || k.KeyId == keyId).Cast<SecurityKey>().ToList();

    private async Task RefreshAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        _lastAttempt = now;
        try
        {
            using var response = await _client.GetAsync(_jwkSetUri, cancellationToken);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken);

            // Yalnız imza için kullanılabilir RSA anahtarları (RS256)
            var keys = new JsonWebKeySet(json).Keys
                .Where(k => k.Kty == JsonWebAlgorithmsKeyTypes.RSA && (k.Use is null or "" or "sig"))
                .ToList();
            _keys = keys;
            _fetchedAt = now;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or ArgumentException or System.Text.Json.JsonException or InvalidOperationException
                                      && !cancellationToken.IsCancellationRequested)
        {
            if (_keys.Count == 0)
            {
                throw new SigningKeysUnavailableException("Google signing keys could not be retrieved", e);
            }
            // Kesinti toleransı: eski anahtarlarla devam, bir sonraki deneme MinRefreshInterval sonra (_lastAttempt)
            _logger.LogWarning(e, "Google JWK set refresh failed, continuing with cached keys");
            _fetchedAt = now - CacheLifetime + MinRefreshInterval;
        }
    }
}
