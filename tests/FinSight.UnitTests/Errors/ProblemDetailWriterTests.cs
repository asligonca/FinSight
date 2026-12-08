using FinSight.SharedKernel.Errors;
using FinSight.UnitTests.Support;
using Microsoft.AspNetCore.Http;

namespace FinSight.UnitTests.Errors;

public class ProblemDetailWriterTests
{
    private static async Task<(DefaultHttpContext Context, string Body)> WriteAsync(ProblemResponse problem, string path = "/api/auth/login")
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        await ProblemDetailWriter.WriteAsync(context, problem);
        context.Response.Body.Position = 0;
        return (context, await new StreamReader(context.Response.Body).ReadToEndAsync());
    }

    [Fact]
    public async Task Write_fieldOrder_isAlphabeticalDetailStatusTitleThenExtensions_withoutTypeAndInstance()
    {
        var problem = new ProblemResponse(409, "Email Conflict", "Email already exists").WithProperty("code", "EMAIL_ALREADY_EXISTS");

        var (_, body) = await WriteAsync(problem, "/api/auth/register");

        body.Should().Be(
            "{\"detail\":\"Email already exists\",\"status\":409,\"title\":\"Email Conflict\",\"code\":\"EMAIL_ALREADY_EXISTS\"}");
    }

    [Fact]
    public async Task Write_setsStatusContentTypeAndContentLength()
    {
        var (context, body) = await WriteAsync(new ProblemResponse(403, "Forbidden", "nope"));

        context.Response.StatusCode.Should().Be(403);
        context.Response.ContentType.Should().Be("application/problem+json");
        context.Response.ContentLength.Should().Be(System.Text.Encoding.UTF8.GetByteCount(body));
    }

    [Fact]
    public async Task Write_nullTitle_usesReasonPhraseOfStatus()
    {
        var (_, body) = await WriteAsync(new ProblemResponse(400, null, "Failed to read request"));

        body.Should().Contain("\"title\":\"Bad Request\"");
    }

    [Fact]
    public async Task Write_emptyOrNullMembers_areOmitted()
    {
        var problem = new ProblemResponse(404, "", null)
            .WithProperty("nothing", null)
            .WithProperty("blank", "")
            .WithProperty("emptyList", new List<string>())
            .WithProperty("emptyMap", new Dictionary<string, string>())
            .WithProperty("kept", "x");

        var (_, body) = await WriteAsync(problem, "/");

        // boş title Spring NON_EMPTY ile atılır (ReasonPhrase'e düşme yalnızca null için); status boş sayılmaz
        body.Should().Be("{\"status\":404,\"kept\":\"x\"}");
    }

    [Fact]
    public async Task Write_instanceIsNeverFilledFromTheRequestPath_onlyWrittenWhenGiven()
    {
        // Çalışan Java uygulaması hiçbir hata gövdesine instance koymuyor (ölçüldü)
        (await WriteAsync(new ProblemResponse(400, "t", "d"), "/other")).Body.Should().NotContain("instance");

        var (_, body) = await WriteAsync(new ProblemResponse(400, "t", "d") { Instance = "/custom" }, "/other");

        body.Should().Be("{\"detail\":\"d\",\"instance\":\"/custom\",\"status\":400,\"title\":\"t\"}");
    }

    [Fact]
    public async Task Write_nonBlankType_isWrittenLast_blankTypeNever()
    {
        var (_, body) = await WriteAsync(new ProblemResponse(400, "t", "d") { Type = "https://example.com/problem" });

        body.Should().Be("{\"detail\":\"d\",\"status\":400,\"title\":\"t\",\"type\":\"https://example.com/problem\"}");
    }

    [Fact]
    public async Task Write_extensionOrderAndReplacement_followSpringSetProperty()
    {
        var problem = new ProblemResponse(403, "Account Pending Deletion", "Account is scheduled for deletion")
            .WithProperty("code", "ACCOUNT_PENDING_DELETION")
            .WithProperty("purgeAt", "2030-01-01T00:00:00Z")
            .WithProperty("code", "REPLACED");

        var (_, body) = await WriteAsync(problem);

        body.Should().EndWith("\"code\":\"REPLACED\",\"purgeAt\":\"2030-01-01T00:00:00Z\"}");
    }

    [Fact]
    public async Task Write_headers_areApplied()
    {
        var problem = new ProblemResponse(429, "Too Many Requests", "later").WithHeader("Retry-After", "42");

        var (context, _) = await WriteAsync(problem);

        context.Response.Headers["Retry-After"].ToString().Should().Be("42");
    }

    [Fact]
    public async Task Write_noTraceId_evenWithActivity()
    {
        using var activity = new System.Diagnostics.Activity("test").Start();

        var (_, body) = await WriteAsync(new ProblemResponse(400, "t", "d"));

        body.Should().NotContain("traceId");
    }

    [Fact]
    public async Task Write_validationProblem_hasErrorsMapInInsertionOrder()
    {
        var errors = new Dictionary<string, List<string>>
        {
            ["firstName"] = ["First name is required"],
            ["email"] = ["Email is required", "Email format is invalid"],
        };

        var (_, body) = await WriteAsync(ValidationProblem.Create(errors), "/api/auth/register");

        body.Should().Be(
            "{\"detail\":\"One or more fields are invalid.\",\"status\":400,\"title\":\"Validation failed\"," +
            "\"errors\":{\"firstName\":[\"First name is required\"],\"email\":[\"Email is required\",\"Email format is invalid\"]}}");
    }

    [Fact]
    public void ToJson_hasNoTypeAndNoInstance()
    {
        ProblemDetailWriter.ToJson(new ProblemResponse(404, "Not Found", "User not found"))
            .Should().Be("{\"detail\":\"User not found\",\"status\":404,\"title\":\"Not Found\"}");
    }
}
