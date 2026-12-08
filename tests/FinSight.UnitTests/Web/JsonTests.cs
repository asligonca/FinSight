using System.Text.Json;
using FinSight.SharedKernel.Web;
using FinSight.UnitTests.Support;

namespace FinSight.UnitTests.Web;

public class JsonTests
{
    private static readonly JsonSerializerOptions Options = FinSightJson.CreateOptions();

    // ---- Instant: ISO_INSTANT ----

    [Theory]
    [InlineData(0L, "1970-01-01T00:00:00Z")]                              // kesir yok
    [InlineData(1_000_000_000L, "1970-01-01T00:00:01Z")]
    [InlineData(120_000_000L, "1970-01-01T00:00:00.120Z")]                // 3 hane
    [InlineData(123_000_000L, "1970-01-01T00:00:00.123Z")]
    [InlineData(1_000_000L, "1970-01-01T00:00:00.001Z")]
    [InlineData(123_456_000L, "1970-01-01T00:00:00.123456Z")]             // 6 hane
    [InlineData(1_000L, "1970-01-01T00:00:00.000001Z")]
    [InlineData(123_456_700L, "1970-01-01T00:00:00.123456700Z")]          // 9 hane (100 ns tick)
    [InlineData(100L, "1970-01-01T00:00:00.000000100Z")]
    public void Format_followsIsoInstantFractionGroups(long nanos, string expected)
    {
        InstantJsonConverter.Format(DateTimeOffset.UnixEpoch.AddTicks(nanos / 100)).Should().Be(expected);
    }

    [Fact]
    public void Format_nonUtcOffset_isConvertedToZ()
    {
        var value = new DateTimeOffset(2024, 5, 1, 12, 0, 0, TimeSpan.FromHours(3));

        InstantJsonConverter.Format(value).Should().Be("2024-05-01T09:00:00Z");
    }

    [Theory]
    [InlineData("2024-05-01T10:00:00Z", 2024, 5, 1, 10, 0, 0)]
    [InlineData("2024-05-01T10:00:00.5Z", 2024, 5, 1, 10, 0, 0)]
    [InlineData("2024-05-01T12:00:00+02:00", 2024, 5, 1, 10, 0, 0)]
    public void Deserialize_isoInstant_isNormalizedToUtc(string text, int y, int mo, int d, int h, int mi, int s)
    {
        var value = JsonSerializer.Deserialize<DateTimeOffset>($"\"{text}\"", Options);

        value.UtcDateTime.Should().BeCloseTo(new DateTime(y, mo, d, h, mi, s, DateTimeKind.Utc), TimeSpan.FromSeconds(1));
        value.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Deserialize_nanosecondPrecision_isTruncatedToTicks()
    {
        var value = JsonSerializer.Deserialize<DateTimeOffset>("\"2024-05-01T10:00:00.123456789Z\"", Options);

        InstantJsonConverter.Format(value).Should().Be("2024-05-01T10:00:00.123456700Z");
    }

    [Theory]
    [InlineData("\"2024-05-01\"")]
    [InlineData("\"2024-05-01 10:00:00Z\"")]
    [InlineData("\"not a date\"")]
    [InlineData("1714557600")]
    [InlineData("\"2024-05-01T10:00:00\"")]   // ofsetsiz: Instant olamaz
    public void Deserialize_invalidInstant_throwsJsonException(string json)
    {
        var act = () => JsonSerializer.Deserialize<DateTimeOffset>(json, Options);

        act.Should().Throw<JsonException>();
    }

    // ---- DateOnly ----

    [Fact]
    public void DateOnly_roundTripsAsIsoLocalDate()
    {
        JsonSerializer.Serialize(new DateOnly(1990, 3, 7), Options).Should().Be("\"1990-03-07\"");
        JsonSerializer.Deserialize<DateOnly>("\"1990-03-07\"", Options).Should().Be(new DateOnly(1990, 3, 7));
    }

    [Theory]
    [InlineData("\"1990-3-7\"")]
    [InlineData("\"07/03/1990\"")]
    [InlineData("\"1990-02-30\"")]
    [InlineData("19900307")]
    public void DateOnly_invalid_throwsJsonException(string json)
    {
        var act = () => JsonSerializer.Deserialize<DateOnly>(json, Options);

        act.Should().Throw<JsonException>();
    }

    // ---- string coercion ----

    [Theory]
    [InlineData("123", "123")]
    [InlineData("1.50", "1.50")]
    [InlineData("true", "true")]
    [InlineData("false", "false")]
    [InlineData("\"abc\"", "abc")]
    public void String_scalarTokens_areCoercedToText(string json, string expected)
    {
        JsonSerializer.Deserialize<string>(json, Options).Should().Be(expected);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[\"a\"]")]
    public void String_structuredToken_isRejected(string json)
    {
        var act = () => JsonSerializer.Deserialize<string>(json, Options);

        act.Should().Throw<JsonException>();
    }

    [Fact]
    public void String_null_staysNull()
    {
        JsonSerializer.Deserialize<string>("null", Options).Should().BeNull();
    }

    // ---- naming, case sensitivity, unknown, null ----

    [Fact]
    public void Deserialize_propertyNames_areCaseSensitive()
    {
        var body = JsonSerializer.Deserialize<SampleJsonBody>("{\"Name\":\"x\",\"name\":\"y\"}", Options)!;

        body.Name.Should().Be("y");
        JsonSerializer.Deserialize<SampleJsonBody>("{\"NAME\":\"x\"}", Options)!.Name.Should().BeNull();
    }

    [Fact]
    public void Deserialize_unknownProperties_areIgnored()
    {
        var body = JsonSerializer.Deserialize<SampleJsonBody>("{\"name\":\"x\",\"whatever\":{\"a\":[1,2]}}", Options)!;

        body.Name.Should().Be("x");
    }

    [Fact]
    public void Deserialize_duplicateProperty_lastWins()
    {
        JsonSerializer.Deserialize<SampleJsonBody>("{\"name\":\"first\",\"name\":\"second\"}", Options)!.Name.Should().Be("second");
    }

    [Fact]
    public void Serialize_usesCamelCaseAndWritesNulls()
    {
        var json = JsonSerializer.Serialize(new SampleJsonBody("Ayşe", null, null, null, SampleKind.GOOGLE, null), Options);

        json.Should().Be("{\"name\":\"Ayşe\",\"count\":null,\"birthday\":null,\"at\":null,\"kind\":\"GOOGLE\",\"nothing\":null}");
    }

    [Fact]
    public void Serialize_doesNotEscapeHtmlOrNonAscii()
    {
        JsonSerializer.Serialize("<a>&'ş", Options).Should().Be("\"<a>&'ş\"");
    }

    [Fact]
    public void Number_fromJsonString_isAccepted()
    {
        JsonSerializer.Deserialize<SampleJsonBody>("{\"count\":\"12\"}", Options)!.Count.Should().Be(12);
    }

    // ---- enum ----

    [Fact]
    public void Enum_isCaseSensitiveAndRejectsNumbers()
    {
        JsonSerializer.Deserialize<SampleKind>("\"LOCAL\"", Options).Should().Be(SampleKind.LOCAL);
        new[] { "\"local\"", "0", "\"0\"", "\"LOCAL,GOOGLE\"", "\"APPLE\"" }.Should().AllSatisfy(json =>
        {
            var act = () => JsonSerializer.Deserialize<SampleKind>(json, Options);
            act.Should().Throw<JsonException>();
        });
    }

    // ---- HTTP uçtan uca ----

    [Fact]
    public async Task Http_roundTrip_usesFinSightJsonSettings()
    {
        await using var app = await TestApp.StartAsync();

        var response = await app.Client.PostAsync("/test/json", new StringContent(
            "{\"name\":123,\"count\":\"7\",\"birthday\":\"1990-03-07\",\"at\":\"2024-05-01T10:00:00.120Z\",\"kind\":\"LOCAL\",\"Ignored\":1}",
            System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be(
            "{\"name\":\"123\",\"count\":7,\"birthday\":\"1990-03-07\",\"at\":\"2024-05-01T10:00:00.120Z\",\"kind\":\"LOCAL\",\"nothing\":null}");
    }

    [Fact]
    public async Task Http_instantWithNanoPrecision_isWrittenInIsoInstantGroups()
    {
        await using var app = await TestApp.StartAsync();

        (await app.Client.GetStringAsync("/test/instant?nanos=123456000")).Should().Be("{\"at\":\"1970-01-01T00:00:00.123456Z\"}");
        (await app.Client.GetStringAsync("/test/instant?nanos=0")).Should().Be("{\"at\":\"1970-01-01T00:00:00Z\"}");
    }
}
