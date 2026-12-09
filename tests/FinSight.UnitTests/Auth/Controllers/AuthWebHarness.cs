using System.Text;
using System.Text.Json;
using FinSight.Modules.Auth;
using FinSight.Modules.Auth.Dtos;
using FinSight.Modules.Auth.Services;
using FinSight.Modules.User;
using FinSight.UnitTests.Support;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FinSight.UnitTests.Auth.Controllers;

internal sealed class AuthWebHarness
{
    public IAuthService AuthService { get; } = Substitute.For<IAuthService>();

    public IGoogleAuthService GoogleAuthService { get; } = Substitute.For<IGoogleAuthService>();

    public IEmailVerificationService EmailVerificationService { get; } = Substitute.For<IEmailVerificationService>();

    public Task<TestApp> StartAsync() => JwtTestSupport.StartAsync(services =>
    {
        services.AddUserWebServices();
        services.AddAuthWebServices();
        services.AddAuthMailServices();
        services.AddSingleton(AuthService);
        services.AddSingleton(GoogleAuthService);
        services.AddSingleton(EmailVerificationService);
    });

    public static HttpRequestMessage Post(TestApp app, string path, string? json = null, long? subject = null, string? cookie = null,
        string? requestedWith = null)
    {
        var request = JwtTestSupport.Request(HttpMethod.Post, path, subject is null ? null : app.AccessToken(subject.Value));
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookie);
        }
        if (requestedWith is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Requested-With", requestedWith);
        }
        return request;
    }

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    public static AuthSession Session(string access, string refresh, long expiresIn = 300)
        => new(access, expiresIn, new IssuedRefreshToken(refresh, JwtTestSupport.Now + TimeSpan.FromDays(14)));

    public const string RawRefreshCookie =
        "refresh_token=raw-refresh; Path=/api/auth; Max-Age=1209600; Expires=Mon, 21 Dec 2026 12:00:00 GMT; Secure; HttpOnly; SameSite=Strict";

    public const string ClearedCookie =
        "refresh_token=; Path=/api/auth; Max-Age=0; Expires=Thu, 01 Jan 1970 00:00:00 GMT; Secure; HttpOnly; SameSite=Strict";
}
