using System.Net;
using System.Text;
using System.Text.Json;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Web;
using FinSight.UnitTests.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.TestHost;

namespace FinSight.UnitTests.Web;

// Çalışan Java uygulamasıyla (Spring Boot 4) yan yana yapılan ölçümün birim güvencesi: güvenlik başlıkları, yol güvenlik duvarı,
// 415/405/OPTIONS ayrıntıları, JSON charset'i, Content-Language. Beklenen değerler Java çıktısından alındı.
public class HttpParityTests
{
    private static Task<TestApp> StartAsync() => TestApp.StartAsync(configureEarly: app =>
    {
        app.UseFinSightPathFirewall();
        app.UseFinSightSecurityHeaders();
    }, configureApp: app => app.UseFinSightJsonRequestCharset());

    private static StringContent Body(string text, string contentType) => new(text, Encoding.UTF8, "text/plain") { Headers = { ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(contentType) } };

    // HttpClient başlıkları ayrıştırıp yeniden biçimlendirir (Cache-Control sırası, "; charset"): ham değer için NonValidated
    private static string? Raw(HttpResponseMessage response, string name)
        => response.Headers.NonValidated.TryGetValues(name, out var v) ? v.ToString()
            : response.Content.Headers.NonValidated.TryGetValues(name, out var c) ? c.ToString() : null;

    private static async Task<HttpResponseMessage> RawAsync(TestApp app, string method, string rawTarget)
    {
        var path = rawTarget.Contains('?') ? rawTarget[..rawTarget.IndexOf('?')] : rawTarget;
        var context = await app.Server.SendAsync(c =>
        {
            c.Request.Method = method;
            c.Request.Path = path;
            c.Features.Get<IHttpRequestFeature>()!.RawTarget = rawTarget;
        });
        var message = new HttpResponseMessage((HttpStatusCode)context.Response.StatusCode);
        message.Content = new StreamContent(context.Response.Body);
        foreach (var header in context.Response.Headers)
        {
            if (!message.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
            {
                message.Content.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
            }
        }
        return message;
    }

    // ---- Spring Security varsayılan başlıkları ----

    [Fact]
    public async Task EveryResponse_carriesTheSpringSecurityHeaders()
    {
        await using var app = await StartAsync();

        foreach (var path in new[] { "/test/empty", "/test/instant?nanos=0", "/test/nope" })
        {
            var response = await app.Client.GetAsync(path);

            response.Headers.GetValues("X-Content-Type-Options").Should().Equal("nosniff");
            response.Headers.GetValues("X-XSS-Protection").Should().Equal("0");
            response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
            Raw(response, "Cache-Control").Should().Be("no-cache, no-store, max-age=0, must-revalidate");
            Raw(response, "Pragma").Should().Be("no-cache");
            Raw(response, "Expires").Should().Be("0");
            response.Headers.Contains("Strict-Transport-Security").Should().BeFalse("yalnız https isteğinde");
        }
    }

    [Fact]
    public async Task ResponseThatSetsItsOwnCacheControl_getsNeitherPragmaNorExpires()
    {
        await using var app = await StartAsync();

        var response = await app.Client.GetAsync("/test/nostore");

        Raw(response, "Cache-Control").Should().Be("no-store");
        Raw(response, "Pragma").Should().BeNull();
        Raw(response, "Expires").Should().BeNull();
        response.Headers.GetValues("X-Frame-Options").Should().Equal("DENY");
    }

    // ---- yol güvenlik duvarı ----

    [Theory]
    [InlineData("/test//boom")]
    [InlineData("/test/./boom")]
    [InlineData("/test/../test/boom")]
    [InlineData("/test/boom/.")]
    [InlineData("/test/boom/..")]
    [InlineData("/test/boom;x=1")]
    [InlineData("/test/boom%3b")]
    [InlineData("/test/boom%3B")]
    [InlineData("/test/%2e/boom")]
    [InlineData("/test/%2E/boom")]
    [InlineData("/test/%25")]
    [InlineData("/test/a/..;/boom")]
    public async Task Firewall_rejectedPaths_return400SpringErrorJson_withoutSecurityHeaders(string rawTarget)
    {
        await using var app = await StartAsync();

        var response = await RawAsync(app, "GET", rawTarget);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Raw(response, "Content-Type").Should().Be("application/json");
        response.Headers.Contains("X-Frame-Options").Should().BeFalse("Java'da reddedilen istekte güvenlik başlıkları yok");
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        json.EnumerateObject().Select(p => p.Name).Should().Equal("timestamp", "status", "error", "path");
        json.GetProperty("status").GetInt32().Should().Be(400);
        json.GetProperty("error").GetString().Should().Be("Bad Request");
        json.GetProperty("path").GetString().Should().Be(rawTarget);
    }

    [Theory]
    [InlineData("/test%2fboom")]
    [InlineData("/test/%2Fboom")]
    [InlineData("/test%5cboom")]
    [InlineData("/test\\boom")]
    public async Task Firewall_encodedSlashAndBackslash_returnTomcatHtmlPage(string rawTarget)
    {
        await using var app = await StartAsync();

        var response = await RawAsync(app, "GET", rawTarget);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Raw(response, "Content-Type").Should().Be("text/html;charset=utf-8");
        Raw(response, "Content-Language").Should().Be("en");
        var html = await response.Content.ReadAsStringAsync();
        html.Should().StartWith("<!doctype html><html lang=\"en\"><head><title>HTTP Status 400 – Bad Request</title>");
        html.Should().EndWith("<body><h1>HTTP Status 400 – Bad Request</h1></body></html>");
        Encoding.UTF8.GetByteCount(html).Should().Be(435);   // Java yanıtının Content-Length değeri
    }

    [Fact]
    public async Task Firewall_normalPathsAndQueryWithSemicolon_pass()
    {
        await using var app = await StartAsync();

        (await RawAsync(app, "GET", "/test/empty")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await RawAsync(app, "GET", "/test/empty?x=;//..")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    // ---- 415 ayrıntıları ----

    [Theory]
    [InlineData("application/xml", "Content-Type 'application/xml;charset=UTF-8' is not supported.")]
    [InlineData("text/plain", "Content-Type 'text/plain;charset=UTF-8' is not supported.")]
    [InlineData("TEXT/Plain", "Content-Type 'text/plain;charset=UTF-8' is not supported.")]
    [InlineData("application/xml; charset=ISO-8859-1", "Content-Type 'application/xml;charset=ISO-8859-1' is not supported.")]
    [InlineData("application/xml;foo=bar", "Content-Type 'application/xml;foo=bar;charset=UTF-8' is not supported.")]
    [InlineData("application/xml;charset=utf-8", "Content-Type 'application/xml;charset=utf-8' is not supported.")]
    [InlineData("application/xml;charset=foo", "Could not parse Content-Type.")]
    public async Task UnsupportedMediaType_detailFollowsTomcatAndSpring(string contentType, string expectedDetail)
    {
        await using var app = await StartAsync();

        var response = await app.Client.PostAsync("/test/register", Body("x", contentType));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"" + expectedDetail + "\",\"status\":415,\"title\":\"Unsupported Media Type\"}");
        response.Headers.GetValues("Accept").Should().Equal("application/json, application/*+json");
        response.Headers.Contains("Accept-Patch").Should().BeFalse();
    }

    [Fact]
    public async Task UnsupportedMediaType_onPatch_alsoSendsAcceptPatch()
    {
        await using var app = await StartAsync();

        var response = await app.Client.PatchAsync("/test/multi", Body("x", "text/plain"));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        response.Headers.GetValues("Accept").Should().Equal("application/json, application/*+json");
        response.Headers.GetValues("Accept-Patch").Should().Equal("application/json, application/*+json");
    }

    [Fact]
    public void UnsupportedMediaType_formEndpoint_usesRawHeaderNullTextAndFormAccept()
    {
        var withHeader = FrameworkProblems.UnsupportedMediaType("application/json", "POST", "application/x-www-form-urlencoded", appendCharset: false, missingContentType: "null");
        var withoutHeader = FrameworkProblems.UnsupportedMediaType(null, "POST", "application/x-www-form-urlencoded", appendCharset: false, missingContentType: "null");

        withHeader.Detail.Should().Be("Content-Type 'application/json' is not supported.");
        withoutHeader.Detail.Should().Be("Content-Type 'null' is not supported.");
        withHeader.Headers.Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>("Accept", "application/x-www-form-urlencoded"));
        FrameworkProblems.UnsupportedMediaType(null).Detail.Should().Be("Content-Type 'application/octet-stream' is not supported.");
    }

    // ---- 405 / OPTIONS ----

    [Fact]
    public async Task MethodNotAllowed_allowHeaderHasNoHead_andFollowsJavaHashOrder()
    {
        await using var app = await StartAsync();

        var multi = await app.Client.PutAsync("/test/multi", Body("{}", "application/json"));
        var single = await app.Client.PutAsync("/test/register", Body("{}", "application/json"));
        var getOnly = await app.Client.PostAsync("/test/instant", Body("{}", "application/json"));

        multi.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        Raw(multi, "Allow").Should().Be("GET, PATCH");
        Raw(single, "Allow").Should().Be("POST");
        Raw(getOnly, "Allow").Should().Be("GET");   // Java: "Allow: GET" (HEAD listelenmez)
    }

    [Theory]
    [InlineData("/test/register", "POST,OPTIONS")]
    [InlineData("/test/instant", "GET,HEAD,OPTIONS")]
    [InlineData("/test/multi", "GET,HEAD,PATCH,OPTIONS")]
    public async Task Options_onKnownPath_returns200WithAllowAndEmptyAcceptHeaders(string path, string allow)
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(new HttpRequestMessage(HttpMethod.Options, path));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Raw(response, "Allow").Should().Be(allow);
        Raw(response, "Accept-Patch").Should().Be(string.Empty);
        Raw(response, "Accept-Query").Should().Be(string.Empty);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Options_onUnknownPath_stays404()
    {
        await using var app = await StartAsync();

        var response = await app.Client.SendAsync(new HttpRequestMessage(HttpMethod.Options, "/test/nope"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---- Bean Validation: eksik/null alanlar ----

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"firstName\":null,\"email\":null}")]
    public async Task NonNullableDto_missingOrNullFields_areValidationErrors_notUnreadableBody(string json)
    {
        await using var app = await StartAsync();

        var response = await app.Client.PostAsync("/test/strict", Body(json, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"detail\":\"One or more fields are invalid.\",\"status\":400,\"title\":\"Validation failed\","
            + "\"errors\":{\"firstName\":[\"First name is required\"],\"email\":[\"Email is required\"]}}");
    }

    // ---- JSON gövde charset'i ----

    [Fact]
    public async Task JsonBody_withLatin1Charset_isDecodedWithThatCharset()
    {
        await using var app = await StartAsync();
        var content = new ByteArrayContent(Encoding.Latin1.GetBytes("{\"name\":\"üç\"}"));
        content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("application/json;charset=ISO-8859-1");

        var response = await app.Client.PostAsync("/test/json", content);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("name").GetString().Should().Be("üç");
    }

    [Fact]
    public async Task JsonBody_withUtf16Charset_isDecoded()
    {
        await using var app = await StartAsync();
        var content = new ByteArrayContent(Encoding.Unicode.GetBytes("{\"name\":\"ş\"}"));
        content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("application/json;charset=utf-16");

        var response = await app.Client.PostAsync("/test/json", content);

        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("name").GetString().Should().Be("ş");
    }

    [Fact]
    public async Task JsonBody_bytesInvalidForTheDeclaredCharset_return400FailedToRead()
    {
        await using var app = await StartAsync();
        var content = new ByteArrayContent([(byte)'{', 0xFD, (byte)'}']);
        content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("application/json;charset=us-ascii");

        var response = await app.Client.PostAsync("/test/json", content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Be("{\"detail\":\"Failed to read request\",\"status\":400,\"title\":\"Bad Request\"}");
    }

    [Fact]
    public async Task JsonBody_withUnknownCharset_is415CouldNotParse()
    {
        await using var app = await StartAsync();

        var response = await app.Client.PostAsync("/test/json", Body("{}", "application/json;charset=foo"));

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Could not parse Content-Type.");
    }

    // ---- Content-Language ----

    [Theory]
    [InlineData(null, "en-US")]
    [InlineData("", "en-US")]
    [InlineData("tr", "tr")]
    [InlineData("tr-TR,tr;q=0.9,en;q=0.8", "tr-TR")]
    [InlineData("en;q=0.5,de;q=0.9", "de")]
    [InlineData("EN-us", "en-US")]
    [InlineData("xx-YY", "xx-YY")]
    [InlineData("*", "und")]
    [InlineData("garbage;;", "en-US")]
    public void RequestLocale_matchesMeasuredJavaContentLanguage(string? acceptLanguage, string expected)
        => RequestLocale.FromAcceptLanguage(acceptLanguage).Should().Be(expected);
}
