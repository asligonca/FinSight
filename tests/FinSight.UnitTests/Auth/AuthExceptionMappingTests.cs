using System.Net;
using FinSight.Api.Errors;
using FinSight.Modules.Auth;
using FinSight.Modules.Auth.Exceptions;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Web;
using FinSight.UnitTests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.UnitTests.Auth;

// Java GlobalExceptionHandler: Auth exception'ları + Spring Security eşlemeleri. Başlık/detail/code metinleri BİREBİR
public class AuthExceptionMappingTests
{
    private static ExceptionProblemRegistry Registry()
    {
        var services = new ServiceCollection();
        services.AddAuthExceptionMappings();
        services.AddFrameworkErrorMappings();
        return (ExceptionProblemRegistry)services.First(d => d.ServiceType == typeof(ExceptionProblemRegistry)).ImplementationInstance!;
    }

    private static ProblemResponse Map(Exception e)
    {
        Registry().TryMap(e, out var problem).Should().BeTrue();
        return problem;
    }

    private static string Json(Exception e) => ProblemDetailWriter.ToJson(Map(e));

    [Fact]
    public void InvalidCurrentPassword_is400WithCode_not401()
    {
        Json(new InvalidCurrentPasswordException()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Invalid Current Password\",\"status\":400,\"detail\":\"Current password is incorrect\",\"code\":\"INVALID_CURRENT_PASSWORD\"}");
    }

    [Fact]
    public void GoogleTokenInvalid_is401WithCode_andNoReasonLeaked()
    {
        var problem = Map(new GoogleTokenInvalidException());

        ProblemDetailWriter.ToJson(problem).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Authentication Failed\",\"status\":401,\"detail\":\"Google sign-in failed\",\"code\":\"GOOGLE_TOKEN_INVALID\"}");
        problem.Headers.Should().BeEmpty();   // Java'da WWW-Authenticate yok
    }

    [Fact]
    public void GoogleSignInUnavailable_is503WithCode()
    {
        Json(new GoogleSignInUnavailableException()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Service Unavailable\",\"status\":503,\"detail\":\"Google sign-in is not available\",\"code\":\"GOOGLE_SIGN_IN_UNAVAILABLE\"}");
    }

    [Fact]
    public void AccountPendingDeletion_is403WithCodeAndPurgeAtAsIsoInstant()
    {
        Json(new AccountPendingDeletionException(DateTimeOffset.Parse("2027-01-06T03:00:00Z"))).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Account Pending Deletion\",\"status\":403,\"detail\":\"Account is scheduled for deletion\","
            + "\"code\":\"ACCOUNT_PENDING_DELETION\",\"purgeAt\":\"2027-01-06T03:00:00Z\"}");
    }

    [Fact]
    public void AccountPendingDeletion_purgeAtKeepsFractionalSecondsLikeInstantToString()
    {
        Json(new AccountPendingDeletionException(DateTimeOffset.Parse("2027-01-06T03:00:00.120Z"))).Should().Contain("\"purgeAt\":\"2027-01-06T03:00:00.120Z\"");
    }

    [Fact]
    public void EmailNotVerified_is403WithCode()
    {
        Json(new EmailNotVerifiedException()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Email Not Verified\",\"status\":403,\"detail\":\"Email address must be verified to perform this action\",\"code\":\"EMAIL_NOT_VERIFIED\"}");
    }

    [Fact]
    public void VerificationResendTooSoon_is429WithRetryAfterHeader_andNoInternalMessage()
    {
        var problem = Map(new VerificationResendTooSoonException(42));

        ProblemDetailWriter.ToJson(problem).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Too Many Requests\",\"status\":429,\"detail\":\"Verification email was requested too recently, please try again later\"}");
        problem.Headers.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("Retry-After", "42"));
    }

    // ---- Api'ye ait genel eşlemeler (Spring Security) ----

    [Fact]
    public void AuthenticationException_is401UnauthorizedWithBearerChallenge()
    {
        var problem = Map(new AuthenticationRequiredException());

        ProblemDetailWriter.ToJson(problem).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Unauthorized\",\"status\":401,\"detail\":\"Authentication required: token is missing, invalid or expired\"}");
        problem.Headers.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("WWW-Authenticate", "Bearer"));
    }

    [Fact]
    public void BadCredentials_is401AuthenticationFailed_mostSpecificMappingWins_andHasNoChallengeHeader()
    {
        var problem = Map(new BadCredentialsException());

        ProblemDetailWriter.ToJson(problem).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Authentication Failed\",\"status\":401,\"detail\":\"Invalid email or password\"}");
        problem.Headers.Should().BeEmpty();
    }

    [Fact]
    public void AccessDenied_is403Forbidden()
    {
        Json(new ForbiddenException()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Forbidden\",\"status\":403,\"detail\":\"You do not have permission to access this resource\"}");
    }

    // Gerçek hat: istek yolu instance olur, başlıklar yazılır, application/problem+json
    [Fact]
    public async Task ThroughThePipeline_writesContentTypeInstanceAndHeaders()
    {
        await using var app = await TestApp.StartAsync(
            services =>
            {
                services.AddAuthExceptionMappings();
                services.AddFrameworkErrorMappings();
            },
            web => web.MapGet("/boom/resend", () => { throw new VerificationResendTooSoonException(7); }));

        var response = await app.Client.GetAsync("/boom/resend");

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/problem+json");
        response.Headers.GetValues("Retry-After").Should().Equal("7");
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"type\":\"about:blank\",\"title\":\"Too Many Requests\",\"status\":429,"
            + "\"detail\":\"Verification email was requested too recently, please try again later\",\"instance\":\"/boom/resend\"}");
    }
}
