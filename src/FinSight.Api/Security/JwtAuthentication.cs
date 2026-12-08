using System.Text.RegularExpressions;
using FinSight.Api.Errors;
using FinSight.Modules.Auth.Security;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FinSight.Api.Security;

// Java SecurityConfig + JwtConfig (oauth2ResourceServer.jwt): Bearer token HS256 ile doğrulanır, oturum yok, çerez yok.
public static class JwtAuthentication
{
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);

    // Önkoşul: AddFinSightSettings (JwtOptions) kaydı. Hatalı/zayıf JWT_SECRET'ta Program açılışta zaten durdurur
    public static IServiceCollection AddFinSightAuthentication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpContextAccessor();

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultForbidScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer();
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearerOptions>();

        // Java anyRequest().authenticated(): kimliği doğrulanmış olmak ya da izin listesinde olmak. Hiçbir uca yazılmamış
        // (unutulmuş) controller de otomatik kilitli kalır; bilinmeyen yollar da bu politikaya girer
        services.AddSingleton<IAuthorizationHandler, AuthenticatedOrPublicHandler>();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().AddRequirements(new AuthenticatedOrPublicRequirement()).Build());
        return services;
    }

    // Sıra: kimlik doğrulama -> bozuk Bearer'ı reddet -> yetkilendirme. Bu hat, eşleşen uç olmayan (bilinmeyen) yollarda da
    // çalışır ve 404 gövdesi ProblemDetailsMiddleware tarafından en dışta, bu hat bittikten SONRA üretildiği için
    // token'sız istek 404 değil 401 alır (Spring: güvenlik filtreleri MVC'den önce).
    public static IApplicationBuilder UseFinSightAuthentication(this IApplicationBuilder app)
    {
        app.UseAuthentication();
        app.UseMiddleware<InvalidBearerMiddleware>();
        return app.UseAuthorization();
    }

    // Spring BearerTokenAuthenticationFilter: Authorization başlığında Bearer token VARSA ve geçersizse, uç herkese açık olsa
    // bile 401 (permitAll "token yoksa geç" demektir, "bozuk token'ı yok say" değil). Token hiç yoksa/Bearer değilse anonim devam.
    internal sealed class InvalidBearerMiddleware(RequestDelegate next)
    {
        public async Task InvokeAsync(HttpContext context)
        {
            var result = await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);
            if (result.Failure is not null)
            {
                await context.ChallengeAsync(JwtBearerDefaults.AuthenticationScheme);
                return;
            }
            await next(context);
        }
    }
}

internal sealed class AuthenticatedOrPublicRequirement : IAuthorizationRequirement;

internal sealed class AuthenticatedOrPublicHandler(IHttpContextAccessor accessor) : AuthorizationHandler<AuthenticatedOrPublicRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AuthenticatedOrPublicRequirement requirement)
    {
        var request = accessor.HttpContext?.Request;
        if (context.User.Identity?.IsAuthenticated == true
            || (request is not null && PublicEndpoints.IsPublic(request.Method, request.Path.Value)))
        {
            context.Succeed(requirement);
        }
        return Task.CompletedTask;
    }
}

// OPUS-ARCH §4: MapInboundClaims=false (claim adı ham "sub"), yalnız HS256, issuer/audience doğrulanmaz, 60 sn saat toleransı
internal sealed partial class ConfigureJwtBearerOptions(JwtOptions jwt, TimeProvider clock) : IConfigureNamedOptions<JwtBearerOptions>
{
    // Spring DefaultBearerTokenResolver
    [GeneratedRegex(@"^Bearer (?<token>[a-zA-Z0-9-._~+/]+=*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerPattern();

    public void Configure(JwtBearerOptions options) => Configure(JwtBearerDefaults.AuthenticationScheme, options);

    public void Configure(string? name, JwtBearerOptions options)
    {
        if (name != JwtBearerDefaults.AuthenticationScheme)
        {
            return;
        }

        options.MapInboundClaims = false;
        options.SaveToken = false;
        options.RequireHttpsMetadata = false; // uzak anahtar/metadata yok
        options.TokenValidationParameters = new TokenValidationParameters
        {
            IssuerSigningKey = new SymmetricSecurityKey(jwt.GetSecretBytes()),
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            // Token'daki alg'e güvenme: yalnız HS256 (alg=none, HS512 vb. reddedilir)
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = JwtAuthentication.ClockSkew,
            LifetimeValidator = JwtLifetimeValidator.Create(clock, JwtAuthentication.ClockSkew),
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = OnMessageReceived,
            OnChallenge = OnChallenge,
            OnForbidden = OnForbidden,
        };
    }

    // Spring: başlık "bearer" ile başlıyorsa ama biçim bozuksa (boşluklu, geçersiz karakterli, token'sız) 401; başlık yoksa ya da
    // başka şemaysa (Basic ...) anonim. .NET'in varsayılanı bozuk biçimi sessizce yok sayardı.
    private static Task OnMessageReceived(MessageReceivedContext context)
    {
        string? header = context.Request.Headers.Authorization.FirstOrDefault();
        if (header is null || !header.StartsWith("bearer", StringComparison.OrdinalIgnoreCase))
        {
            context.NoResult();
            return Task.CompletedTask;
        }

        var match = BearerPattern().Match(header);
        if (match.Success)
        {
            context.Token = match.Groups["token"].Value;
        }
        else
        {
            context.Fail("Bearer token is malformed");
        }
        return Task.CompletedTask;
    }

    // Token yok / sahte / süresi dolmuş / bozuk -> HEPSİ aynı cevap; iç sebep dışarı çıkmaz (WWW-Authenticate'te error= da yok)
    private static async Task OnChallenge(JwtBearerChallengeContext context)
    {
        context.HandleResponse();
        await ProblemDetailWriter.WriteAsync(context.HttpContext, FrameworkErrorMappings.Unauthorized());
    }

    // Kimlik belli, yetki yok. Rol/politika olmadığı için bugün tetiklenmez; Java handleAccessDenied ile aynı gövde
    private static Task OnForbidden(ForbiddenContext context)
        => ProblemDetailWriter.WriteAsync(context.HttpContext, FrameworkErrorMappings.Forbidden());
}
