using System.Text;
using FinSight.Modules.Auth.Mail;
using FinSight.Modules.Auth.Services;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Validation;
using FinSight.SharedKernel.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace FinSight.Modules.Auth.Controllers;

[ApiController]
[Route("api/auth/verify-email")]
public sealed class EmailVerificationController(IEmailVerificationService emailVerificationService, IVerifyEmailPages pages) : ControllerBase
{
    [AcceptVerbs("GET", "HEAD")]
    public async Task<IActionResult> Page()
        => new SensitiveHtmlResult(200, await pages.RenderPageAsync(TokenParameter()));

    [HttpPost]
    public async Task<IActionResult> Verify(CancellationToken cancellationToken)
    {
        if (!IsFormUrlEncoded(Request.ContentType))
        {
            return new ProblemActionResult(FrameworkProblems.UnsupportedMediaType(Request.ContentType, Request.Method, FormUrlEncoded, appendCharset: false, missingContentType: "null"));
        }

        var result = await emailVerificationService.VerifyAsync(TokenParameter(), cancellationToken);
        var page = await pages.RenderResultAsync(result);
        return new SensitiveHtmlResult(page.StatusCode, page.Html);
    }

    private const string FormUrlEncoded = "application/x-www-form-urlencoded";

    private static bool IsFormUrlEncoded(string? contentType)
        => MediaTypeHeaderValue.TryParse(contentType, out var parsed) && parsed.MediaType.Equals(FormUrlEncoded, StringComparison.OrdinalIgnoreCase);

    private string TokenParameter()
    {
        var values = Request.Query["token"];
        if (Request.Method == HttpMethods.Post && Request.HasFormContentType)
        {
            values = Microsoft.Extensions.Primitives.StringValues.Concat(values, Request.Form["token"]);
        }
        return values.ToString();
    }

    private sealed class SensitiveHtmlResult(int statusCode, string html) : IActionResult
    {
        public async Task ExecuteResultAsync(ActionContext context)
        {
            var response = context.HttpContext.Response;
            response.StatusCode = statusCode;
            response.Headers[IVerifyEmailPages.ReferrerPolicyHeader] = IVerifyEmailPages.ReferrerPolicyValue;
            response.Headers[HeaderNames.CacheControl] = IVerifyEmailPages.CacheControlValue;
            response.Headers[HeaderNames.ContentType] = IVerifyEmailPages.ContentType;
            response.Headers[HeaderNames.ContentLanguage] = RequestLocale.FromAcceptLanguage(context.HttpContext.Request.Headers.AcceptLanguage.ToString());
            var body = Encoding.UTF8.GetBytes(html);
            response.ContentLength = body.Length;
            await response.Body.WriteAsync(body, context.HttpContext.RequestAborted);
        }
    }
}
