using System.Net;
using FinSight.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FinSight.IntegrationTests.Api;

// Opus bulgusu 1: kimliksiz büyük non-UTF8 gövde okunmadan 401 alır (Spring Security gövdeyi okumaz); Kestrel gövde sınırı 1 MB.
public class RequestBodyLimitTests
{
    private static WebApplicationFactory<Program> Factory() => new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("JWT_SECRET", "dGVzdC1qd3Qtc2VjcmV0LXRlc3Qtand0LXNlY3JldC0xMjM0NTY3OA==");
        b.UseSetting("DB_PASSWORD", "unused");
        b.UseSetting("FINSIGHT_MIGRATE", "false");
    });

    private sealed class CountingBody(long length) : Stream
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
            buffer[..n].Fill(0xE9);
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

    [Fact]
    public async Task UnauthenticatedLargeNonUtf8Body_onProtectedEndpoint_neverTouchesTheBody()
    {
        await using var factory = Factory();
        var body = new CountingBody(25L * 1024 * 1024);

        var context = await factory.Server.SendAsync(c =>
        {
            c.Request.Method = "PATCH";
            c.Request.Path = "/api/users/me";
            c.Request.ContentType = "application/json;charset=ISO-8859-1";
            c.Request.ContentLength = body.Length;
            c.Request.Body = body;
        });

        context.Response.StatusCode.Should().Be(401);
        body.BytesRead.Should().Be(0);
    }

    [Fact]
    public void Kestrel_requestBodyLimit_isOneMegabyte()
    {
        using var factory = Factory();

        var limit = factory.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value.Limits.MaxRequestBodySize;

        limit.Should().Be(1024 * 1024);
    }
}
