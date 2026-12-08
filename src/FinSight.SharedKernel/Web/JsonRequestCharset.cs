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
                // Gövde TAMPONLANMAZ: bayt bayt UTF-8'e akıtılır. Kimliksiz büyük bir gövde bellekte kopyalanmasın diye bu ara katman
                // kimlik doğrulamadan SONRA çalışır (Spring Security gövdeyi okumadan 401 verir); gövde ancak controller okurken çevrilir.
                var strict = Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                request.Body = new StrictTranscodingStream(Encoding.CreateTranscodingStream(request.Body, strict, Encoding.UTF8, leaveOpen: true));
                // Çevrilen uzunluk önceden bilinmez; eski Content-Length kalırsa okuyucular erken keser ya da bekler
                request.ContentLength = null;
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

// Geçersiz bayt dizisinde DecoderFallbackException yerine JsonException fırlatır: ProblemDetailsMiddleware bunu
// "Failed to read request" 400'üne çevirir (Spring HttpMessageNotReadableException).
internal sealed class StrictTranscodingStream(Stream inner) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        try
        {
            return inner.Read(buffer);
        }
        catch (DecoderFallbackException)
        {
            throw Invalid();
        }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        try
        {
            return await inner.ReadAsync(buffer, cancellationToken);
        }
        catch (DecoderFallbackException)
        {
            throw Invalid();
        }
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }
        base.Dispose(disposing);
    }

    private static JsonException Invalid() => new("Request body is not valid in its declared charset");
}
