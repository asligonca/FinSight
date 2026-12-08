using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace FinSight.SharedKernel.Web;

// Spring/Jackson JSON gövdesini istekteki charset ile okur (ör. application/json;charset=ISO-8859-1 -> 200; ölçüldü).
// ASP.NET'in JSON biçimlendiricisi yalnız UTF-8/16'yı kabul edip diğerlerine 415 verir. Burada bilinen charset'li JSON gövde
// UTF-8'e çevrilir (geçersiz bayt -> 400 "Failed to read request"); charset'i bilinmeyen değer Content-Type ayrıştırma hatasıdır
// (ProblemDetail 415 "Could not parse Content-Type." — FrameworkProblems.TryNormalizeContentType).
public static class JsonRequestCharset
{
    public static IApplicationBuilder UseFinSightJsonRequestCharset(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (request.ContentLength is not (null or 0) && MediaTypeHeaderValue.TryParse(request.ContentType, out var parsed)
                && IsJson(parsed) && parsed.Charset.HasValue
                && TryGetEncoding(parsed.Charset.Value, out var encoding) && encoding.CodePage != Encoding.UTF8.CodePage)
            {
                using var buffer = new MemoryStream();
                await request.Body.CopyToAsync(buffer, context.RequestAborted);
                var strict = Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                string text;
                try
                {
                    text = strict.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
                }
                catch (DecoderFallbackException)
                {
                    throw new JsonException("Request body is not valid in its declared charset");
                }

                var utf8 = Encoding.UTF8.GetBytes(text);
                request.Body = new MemoryStream(utf8);
                request.ContentLength = utf8.Length;
                parsed.Charset = "utf-8";
                request.ContentType = parsed.ToString();
            }
            await next(context);
        });

    public static bool TryGetEncoding(string charset, out Encoding encoding)
    {
        try
        {
            encoding = Encoding.GetEncoding(charset.Trim('"'));
            return true;
        }
        catch (ArgumentException)
        {
            encoding = Encoding.UTF8;
            return false;
        }
    }

    private static bool IsJson(MediaTypeHeaderValue type)
        => type.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
           || (type.MediaType.HasValue && type.MediaType.Value.EndsWith("+json", StringComparison.OrdinalIgnoreCase));
}
