using FinSight.SharedKernel.Configuration;

namespace FinSight.UnitTests.Configuration;

public class DurationParserTests
{
    [Theory]
    [InlineData("5m", 5 * 60_000L)]
    [InlineData("24h", 24 * 3_600_000L)]
    [InlineData("30d", 30 * 86_400_000L)]
    [InlineData("60s", 60_000L)]
    [InlineData("500ms", 500L)]
    [InlineData("1500", 1500L)]
    [InlineData("0", 0L)]
    [InlineData("-5m", -5 * 60_000L)]
    [InlineData("+5m", 5 * 60_000L)]
    [InlineData("5M", 5 * 60_000L)]
    [InlineData(" 5m ", 5 * 60_000L)]
    public void Parse_simpleStyle_returnsExpectedMilliseconds(string text, long expectedMs)
    {
        DurationParser.Parse(text).TotalMilliseconds.Should().Be(expectedMs);
    }

    [Theory]
    [InlineData("PT5M", 5 * 60_000L)]
    [InlineData("pt5m", 5 * 60_000L)]
    [InlineData("PT24H", 24 * 3_600_000L)]
    [InlineData("P30D", 30 * 86_400_000L)]
    [InlineData("P1DT2H3M4S", 86_400_000L + (2 * 3_600_000L) + (3 * 60_000L) + 4_000L)]
    [InlineData("PT0.5S", 500L)]
    [InlineData("PT1.250S", 1250L)]
    [InlineData("PT60S", 60_000L)]
    [InlineData("-PT5M", -5 * 60_000L)]
    [InlineData("PT-5M", -5 * 60_000L)]
    [InlineData("PT-0.5S", -500L)]
    public void Parse_isoStyle_returnsExpectedMilliseconds(string text, long expectedMs)
    {
        DurationParser.Parse(text).TotalMilliseconds.Should().Be(expectedMs);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("5x")]
    [InlineData("5 m")]
    [InlineData("1.5h")]
    [InlineData("5mm")]
    [InlineData("P")]
    [InlineData("PT")]
    [InlineData("P1W")]
    [InlineData("PT5")]
    [InlineData("P1Y")]
    public void Parse_invalid_throwsSettingsException(string text)
    {
        var act = () => DurationParser.Parse(text);

        act.Should().Throw<SettingsException>();
    }

    [Fact]
    public void Parse_null_throwsSettingsException()
    {
        var act = () => DurationParser.Parse(null);

        act.Should().Throw<SettingsException>();
    }

    [Fact]
    public void Parse_overflow_throwsSettingsException()
    {
        var act = () => DurationParser.Parse("999999999999999999d");

        act.Should().Throw<SettingsException>();
    }

    [Fact]
    public void Parse_subMillisecondUnits_convertsToTicks()
    {
        DurationParser.Parse("1000us").Should().Be(TimeSpan.FromMilliseconds(1));
        DurationParser.Parse("1000000ns").Should().Be(TimeSpan.FromMilliseconds(1));
    }
}
