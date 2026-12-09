using FinSight.Modules.Auth.Exceptions;
using FinSight.SharedKernel.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FinSight.Modules.Auth.Security;

public sealed class GoogleIdTokenVerifier : IGoogleIdTokenVerifier
{
    internal static readonly IReadOnlyCollection<string> Issuers = ["https://accounts.google.com", "accounts.google.com"];

    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);
    private const int NameMax = 100;

    private readonly string _clientId;
    private readonly IGoogleSigningKeySource? _keys;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };

    public GoogleIdTokenVerifier(string? clientId, IGoogleSigningKeySource? keys, TimeProvider clock, ILogger<GoogleIdTokenVerifier>? logger = null)
    {
        _clientId = clientId ?? string.Empty;
        _keys = TextNormalizer.IsBlank(clientId) || clientId is null ? null : keys;
        _clock = clock;
        _logger = logger ?? NullLogger<GoogleIdTokenVerifier>.Instance;
    }

    public bool IsConfigured => _keys is not null;

    public async Task<GoogleProfile> VerifyAsync(string idToken, CancellationToken cancellationToken = default)
    {
        if (_keys is null)
        {
            throw new GoogleSignInUnavailableException();
        }

        JsonWebToken jwt;
        try
        {
            var parsed = new JsonWebToken(idToken);
            var keys = await _keys.GetSigningKeysAsync(parsed.Kid, cancellationToken);
            var result = await _handler.ValidateTokenAsync(parsed, BuildParameters(keys));
            if (!result.IsValid || result.SecurityToken is not JsonWebToken validated)
            {
                _logger.LogDebug("Google ID token rejected: {Reason}", result.Exception?.GetType().Name);
                throw new GoogleTokenInvalidException();
            }
            jwt = validated;
        }
        catch (GoogleTokenInvalidException)
        {
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            _logger.LogDebug("Google ID token could not be verified: {Reason}", e.GetType().Name);
            throw new GoogleTokenInvalidException();
        }

        var sub = ClaimAsString(jwt, "sub");
        var email = ClaimAsString(jwt, "email");
        if (sub is null || TextNormalizer.IsBlank(sub) || email is null || TextNormalizer.IsBlank(email))
        {
            throw new GoogleTokenInvalidException();
        }
        return new GoogleProfile(sub, email, IsTrue(jwt, "email_verified"), FirstNameOf(jwt, email), LastNameOf(jwt));
    }

    private TokenValidationParameters BuildParameters(IReadOnlyList<SecurityKey> keys) => new()
    {
        IssuerSigningKeys = keys,
        ValidateIssuerSigningKey = true,
        RequireSignedTokens = true,
        ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ClockSkew = ClockSkew,
        LifetimeValidator = JwtLifetimeValidator.Create(_clock, ClockSkew),
        ValidateIssuer = true,
        IssuerValidator = (issuer, _, _) => issuer is not null && Issuers.Contains(issuer)
            ? issuer
            : throw new SecurityTokenInvalidIssuerException("Invalid issuer"),
        ValidateAudience = true,
        AudienceValidator = (audiences, _, _) => audiences is not null && audiences.Contains(_clientId, StringComparer.Ordinal),
    };

    private static bool IsTrue(JsonWebToken jwt, string name)
        => jwt.TryGetPayloadValue<object>(name, out var claim)
           && (claim is bool b ? b : string.Equals(claim?.ToString(), "true", StringComparison.OrdinalIgnoreCase));

    private static string? ClaimAsString(JsonWebToken jwt, string name)
    {
        if (!jwt.TryGetPayloadValue<object>(name, out var claim))
        {
            return null;
        }
        return claim switch
        {
            string s => s,
            bool b => b ? "true" : "false",
            IFormattable number when claim.GetType().IsPrimitive || claim is decimal => number.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private static string FirstNameOf(JsonWebToken jwt, string email)
        => Truncate(FirstNonBlank(
            ClaimAsString(jwt, "given_name"),
            ClaimAsString(jwt, "name"),
            email[..Math.Max(1, email.IndexOf('@'))]));

    private static string? LastNameOf(JsonWebToken jwt)
    {
        var family = ClaimAsString(jwt, "family_name");
        return family is null || TextNormalizer.IsBlank(family) ? null : Truncate(family);
    }

    private static string FirstNonBlank(params string?[] values)
    {
        foreach (var value in values)
        {
            if (value is not null && !TextNormalizer.IsBlank(value))
            {
                return TextNormalizer.Trim(value);
            }
        }
        return string.Empty;
    }

    private static string Truncate(string value)
    {
        var trimmed = TextNormalizer.Trim(value);
        if (trimmed.Length <= NameMax)
        {
            return trimmed;
        }
        var length = char.IsHighSurrogate(trimmed[NameMax - 1]) ? NameMax - 1 : NameMax;
        return trimmed[..length];
    }
}
