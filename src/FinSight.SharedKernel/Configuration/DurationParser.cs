using System.Globalization;
using System.Text.RegularExpressions;

namespace FinSight.SharedKernel.Configuration;

public static partial class DurationParser
{
    [GeneratedRegex(@"^([+-]?\d+)([a-zA-Z]{0,2})$")]
    private static partial Regex SimplePattern();

    [GeneratedRegex(@"^([-+]?)P(?:([-+]?[0-9]+)D)?(T(?:([-+]?[0-9]+)H)?(?:([-+]?[0-9]+)M)?(?:([-+]?[0-9]+)(?:[.,]([0-9]{0,9}))?S)?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex IsoPattern();

    public static TimeSpan Parse(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new SettingsException("Duration value is empty");
        }

        var text = value.Trim();
        try
        {
            if (text.Length > 0 && (text[0] == 'P' || text[0] == 'p' || ((text[0] == '+' || text[0] == '-') && text.Length > 1 && (text[1] == 'P' || text[1] == 'p'))))
            {
                return ParseIso(text);
            }
            return ParseSimple(text);
        }
        catch (OverflowException e)
        {
            throw new SettingsException("Duration value is out of range", e);
        }
    }

    private static TimeSpan ParseSimple(string text)
    {
        var m = SimplePattern().Match(text);
        if (!m.Success)
        {
            throw new SettingsException($"'{text}' is not a valid duration");
        }

        var number = long.Parse(m.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var unit = m.Groups[2].Value;
        return unit.ToLowerInvariant() switch
        {
            "" or "ms" => FromTicks(number, TimeSpan.TicksPerMillisecond),
            "ns" => TimeSpan.FromTicks(number / 100),
            "us" => FromTicks(number, 10),
            "s" => FromTicks(number, TimeSpan.TicksPerSecond),
            "m" => FromTicks(number, TimeSpan.TicksPerMinute),
            "h" => FromTicks(number, TimeSpan.TicksPerHour),
            "d" => FromTicks(number, TimeSpan.TicksPerDay),
            _ => throw new SettingsException($"Unknown duration unit '{unit}' in '{text}'"),
        };
    }

    private static TimeSpan FromTicks(long number, long ticksPerUnit) => TimeSpan.FromTicks(checked(number * ticksPerUnit));

    private static TimeSpan ParseIso(string text)
    {
        var m = IsoPattern().Match(text);
        if (!m.Success || (m.Groups[3].Success && m.Groups[3].Value == "T") || (!m.Groups[2].Success && !m.Groups[3].Success))
        {
            throw new SettingsException($"'{text}' is not a valid ISO-8601 duration");
        }

        var negate = m.Groups[1].Value == "-";
        long ticks = 0;
        if (m.Groups[2].Success)
        {
            ticks = checked(ticks + (ParseLong(m.Groups[2].Value) * TimeSpan.TicksPerDay));
        }
        if (m.Groups[4].Success)
        {
            ticks = checked(ticks + (ParseLong(m.Groups[4].Value) * TimeSpan.TicksPerHour));
        }
        if (m.Groups[5].Success)
        {
            ticks = checked(ticks + (ParseLong(m.Groups[5].Value) * TimeSpan.TicksPerMinute));
        }
        if (m.Groups[6].Success)
        {
            var secondsText = m.Groups[6].Value;
            var seconds = ParseLong(secondsText);
            var fraction = m.Groups[7].Success ? m.Groups[7].Value : string.Empty;
            long fractionTicks = 0;
            if (fraction.Length > 0)
            {
                var nanos = long.Parse(fraction.PadRight(9, '0'), CultureInfo.InvariantCulture);
                fractionTicks = nanos / 100;
                if (secondsText.StartsWith('-'))
                {
                    fractionTicks = -fractionTicks;
                }
            }
            ticks = checked(ticks + (seconds * TimeSpan.TicksPerSecond) + fractionTicks);
        }
        return TimeSpan.FromTicks(negate ? checked(-ticks) : ticks);
    }

    private static long ParseLong(string value) => long.Parse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
}
