using System.Text;
using FinSight.Modules.Auth.Mail;
using FinSight.Modules.Auth.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace FinSight.Modules.Auth.Controllers;

// HTML döner (Java @Controller). Mail güvenlik tarayıcıları linki önceden açabilir: GET hiçbir şeyi değiştirmez (Ders 48).
[ApiController]
[Route("api/auth/verify-email")]
public sealed class EmailVerificationController(IEmailVerificationService emailVerificationService, IVerifyEmailPages pages) : ControllerBase
{
    // Servise HİÇ dokunmaz: token burada kontrol edilmez, sadece forma taşınır (KARAR 4.3-a)
    [HttpGet]
    public async Task<IActionResult> Page()
        => new SensitiveHtmlResult(200, await pages.RenderPageAsync(TokenParameter()));

    [HttpPost]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Verify(CancellationToken cancellationToken)
    {
        // Spring consumes: Content-Type hiç yoksa application/octet-stream sayılır ve eşleşmez (415). ASP.NET [Consumes] başlıksız isteği geçirir
        if (!Request.HasFormContentType)
        {
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        var result = await emailVerificationService.VerifyAsync(TokenParameter(), cancellationToken);
        var page = await pages.RenderResultAsync(result);
        return new SensitiveHtmlResult(page.StatusCode, page.Html);
    }

    // Java @RequestParam(name="token", defaultValue=""): servlet parametresi = sorgu dizgesi + (POST'ta) form gövdesi.
    // Parametre yoksa "" ; birden çok değer varsa Spring bunları "," ile birleştirir (StringValues.ToString da öyle)
    private string TokenParameter()
    {
        var values = Request.Query["token"];
        if (Request.Method == HttpMethods.Post && Request.HasFormContentType)
        {
            values = Microsoft.Extensions.Primitives.StringValues.Concat(values, Request.Form["token"]);
        }
        return values.ToString();
    }

    // Token URL'de taşınır: Referer ile sızmasın, önbelleğe girmesin. Content-Type Spring görünümü varsayılanıyla aynı
    private sealed class SensitiveHtmlResult(int statusCode, string html) : IActionResult
    {
        public async Task ExecuteResultAsync(ActionContext context)
        {
            var response = context.HttpContext.Response;
            response.StatusCode = statusCode;
            response.Headers[IVerifyEmailPages.ReferrerPolicyHeader] = IVerifyEmailPages.ReferrerPolicyValue;
            response.Headers[HeaderNames.CacheControl] = IVerifyEmailPages.CacheControlValue;
            response.Headers[HeaderNames.ContentType] = IVerifyEmailPages.ContentType;
            var body = Encoding.UTF8.GetBytes(html);
            response.ContentLength = body.Length;
            await response.Body.WriteAsync(body, context.HttpContext.RequestAborted);
        }
    }
}
