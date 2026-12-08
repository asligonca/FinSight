using System.Text;
using FinSight.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace FinSight.UnitTests.Web;

// Opus bulgusu 1: non-UTF8 JSON gövdesi tamponlanmaz, akış hâlinde UTF-8'e çevrilir (kimliksiz büyük gövde bellek şişirmesin).
public class JsonRequestCharsetStreamingTests
{
    // Üretilen bayt sayısını sayan, belleği tutmayan yapay gövde
    internal sealed class GeneratedBody(long length, byte value) : Stream
    {
        private long _produced;

        public long BytesRead => Interlocked.Read(ref _produced);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position { get => _produced; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var n = (int)Math.Min(buffer.Length, length - _produced);
            buffer[..n].Fill(value);
            Interlocked.Add(ref _produced, n);
            return n;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Read(buffer.Span));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static RequestDelegate Pipeline(Func<HttpContext, Task> terminal)
    {
        var builder = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());
        builder.UseFinSightJsonRequestCharset();
        return builder.Use(_ => async ctx => await terminal(ctx)).Build();
    }

    [Fact]
    public async Task LargeLatin1Body_isNotBufferedUpFront_andOnlyReadAsTheConsumerReads()
    {
        const long size = 25L * 1024 * 1024;
        var source = new GeneratedBody(size, 0xE9);
        var context = new DefaultHttpContext();
        context.Request.Body = source;
        context.Request.ContentType = "application/json;charset=ISO-8859-1";
        context.Request.ContentLength = size;
        long readByConsumer = 0;

        await Pipeline(async ctx =>
        {
            var buffer = new byte[100];
            readByConsumer = await ctx.Request.Body.ReadAsync(buffer);
        })(context);

        readByConsumer.Should().BeGreaterThan(0);
        source.BytesRead.Should().BeLessThan(1024 * 1024, "gövde peşinen değil, tüketici okudukça akıtılmalı");
    }

    [Fact]
    public async Task TranscodedBody_dropsTheStaleContentLength_andDeclaresUtf8()
    {
        var body = Encoding.Latin1.GetBytes("{\"name\":\"üç\"}");
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(body);
        context.Request.ContentType = "application/json;charset=ISO-8859-1";
        context.Request.ContentLength = body.Length;
        string? text = null;
        long? length = 0;
        string? contentType = null;

        await Pipeline(async ctx =>
        {
            length = ctx.Request.ContentLength;
            contentType = ctx.Request.ContentType;
            using var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8);
            text = await reader.ReadToEndAsync();
        })(context);

        text.Should().Be("{\"name\":\"üç\"}");
        length.Should().BeNull("çevrilen uzunluk önceden bilinmez");
        contentType.Should().Contain("utf-8");
    }

    [Fact]
    public async Task InvalidBytesForTheDeclaredCharset_surfaceAsJsonExceptionWhileReading()
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream([(byte)'{', 0xFD, (byte)'}']);
        context.Request.ContentType = "application/json;charset=us-ascii";
        context.Request.ContentLength = 3;

        var act = () => Pipeline(async ctx =>
        {
            using var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8);
            await reader.ReadToEndAsync();
        })(context);

        await act.Should().ThrowAsync<System.Text.Json.JsonException>();
    }
}
