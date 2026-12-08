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
            "{\"detail\":\"Current password is incorrect\",\"status\":400,\"title\":\"Invalid Current Password\",\"code\":\"INVALID_CURRENT_PASSWORD\"}");
    }

    [Fact]
    public void GoogleTokenInvalid_is401WithCode_andNoReasonLeaked()
    {
        var problem = Map(new GoogleTokenInvalidException());

        ProblemDetailWriter.ToJson(problem).Should().Be(
            "{\"detail\":\"Google sign-in failed\",\"status\":401,\"title\":\"Authentication Failed\",\"code\":\"GOOGLE_TOKEN_INVALID\"}");
        problem.Headers.Should().BeEmpty();   // Java'da WWW-Authenticate yok
    }

    [Fact]
    public void GoogleSignInUnavailable_is503WithCode()
    {
        Json(new GoogleSignInUnavailableException()).Should().Be(
            "{\"detail\":\"Google sign-in is not available\",\"status\":503,\"title\":\"Service Unavailable\",\"code\":\"GOOGLE_SIGN_IN_UNAVAILABLE\"}");
    }

    [Fact]
    public void AccountPendingDeletion_is403WithCodeAndPurgeAtAsIsoInstant()
    {
        Json(new AccountPendingDeletionException(DateTimeOffset.Parse("2027-01-06T03:00:00Z"))).Should().Be(
            "{\"detail\":\"Account is scheduled for deletion\",\"status\":403,\"title\":\"Account Pending Deletion\","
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
            "{\"detail\":\"Email address must be verified to perform this action\",\"status\":403,\"title\":\"Email Not Verified\",\"code\":\"EMAIL_NOT_VERIFIED\"}");
    }

    [Fact]
    public void VerificationResendTooSoon_is429WithRetryAfterHeader_andNoInternalMessage()
    {
        var problem = Map(new VerificationResendTooSoonException(42));

        ProblemDetailWriter.ToJson(problem).Should().Be(
            "{\"detail\":\"Verification email was requested too recently, please try again later\",\"status\":429,\"title\":\"Too Many Requests\"}");
        problem.Headers.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("Retry-After", "42"));
    }

    // ---- Api'ye ait genel eşlemeler (Spring Security) ----

    [Fact]
    public void AuthenticationException_is401UnauthorizedWithBearerChallenge()
    {
        var problem = Map(new AuthenticationRequiredException());

        ProblemDetailWriter.ToJson(problem).Should().Be(
            "{\"detail\":\"Authentication required: token is missing, invalid or expired\",\"status\":401,\"title\":\"Unauthorized\"}");
        problem.Headers.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("WWW-Authenticate", "Bearer"));
    }

    [Fact]
    public void BadCredentials_is401AuthenticationFailed_mostSpecificMappingWins_andHasNoChallengeHeader()
    {
        var problem = Map(new BadCredentialsException());

        ProblemDetailWriter.ToJson(problem).Should().Be(
            "{\"detail\":\"Invalid email or password\",\"status\":401,\"title\":\"Authentication Failed\"}");
        problem.Headers.Should().BeEmpty();
    }

    [Fact]
    public void AccessDenied_is403Forbidden()
    {
        Json(new ForbiddenException()).Should().Be(
            "{\"detail\":\"You do not have permission to access this resource\",\"status\":403,\"title\":\"Forbidden\"}");
    }

    // Gerçek hat: instance YAZILMAZ (Java ölçümü), başlıklar yazılır, application/problem+json
    [Fact]
    public async Task ThroughThePipeline_writesContentTypeNoInstanceAndHeaders()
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
            "{\"detail\":\"Verification email was requested too recently, please try again later\",\"status\":429,\"title\":\"Too Many Requests\"}");
    }
}
