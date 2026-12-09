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

public static class JwtAuthentication
{
    public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(60);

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

        services.AddSingleton<IAuthorizationHandler, AuthenticatedOrPublicHandler>();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().AddRequirements(new AuthenticatedOrPublicRequirement()).Build());
        return services;
    }

    public static IApplicationBuilder UseFinSightAuthentication(this IApplicationBuilder app)
    {
        app.UseAuthentication();
        app.UseMiddleware<InvalidBearerMiddleware>();
        return app.UseAuthorization();
    }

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

internal sealed partial class ConfigureJwtBearerOptions(JwtOptions jwt, TimeProvider clock) : IConfigureNamedOptions<JwtBearerOptions>
{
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
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            IssuerSigningKey = new SymmetricSecurityKey(jwt.GetSecretBytes()),
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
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

    private static async Task OnChallenge(JwtBearerChallengeContext context)
    {
        context.HandleResponse();
        await ProblemDetailWriter.WriteAsync(context.HttpContext, FrameworkErrorMappings.Unauthorized());
    }

    private static Task OnForbidden(ForbiddenContext context)
        => ProblemDetailWriter.WriteAsync(context.HttpContext, FrameworkErrorMappings.Forbidden());
}
