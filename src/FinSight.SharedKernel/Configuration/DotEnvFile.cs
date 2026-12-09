using System.Globalization;
using System.Text;

namespace FinSight.SharedKernel.Configuration;

public static class DotEnvFile
{
    public static IReadOnlyDictionary<string, string> Parse(string content)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var logical in LogicalLines(content))
        {
            var line = StripExport(logical);

            var keyLen = 0;
            var valueStart = line.Length;
            var hasSeparator = false;
            var precedingBackslash = false;
            while (keyLen < line.Length)
            {
                var c = line[keyLen];
                if ((c == '=' || c == ':') && !precedingBackslash)
                {
                    valueStart = keyLen + 1;
                    hasSeparator = true;
                    break;
                }
                if (IsWhitespace(c) && !precedingBackslash)
                {
                    valueStart = keyLen + 1;
                    break;
                }
                precedingBackslash = c == '\\' && !precedingBackslash;
                keyLen++;
            }
            while (valueStart < line.Length)
            {
                var c = line[valueStart];
                if (!IsWhitespace(c))
                {
                    if (!hasSeparator && (c == '=' || c == ':'))
                    {
                        hasSeparator = true;
                    }
                    else
                    {
                        break;
                    }
                }
                valueStart++;
            }

            var key = Unescape(line[..keyLen]);
            var value = Unescape(line[valueStart..]);
            if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }
            result[key] = value;
        }
        return result;
    }

    private static bool IsWhitespace(char c) => c is ' ' or '\t' or '\f';

    private static string StripExport(string line)
        => line.Length > 7 && line.StartsWith("export", StringComparison.Ordinal) && (line[6] == ' ' || line[6] == '\t')
            ? line[7..].TrimStart(' ', '\t', '\f')
            : line;

    private static IEnumerable<string> LogicalLines(string content)
    {
        var physical = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var i = 0;
        while (i < physical.Length)
        {
            var line = physical[i++].TrimStart(' ', '\t', '\f');
            if (line.Length == 0 || line[0] == '#' || line[0] == '!')
            {
                continue;
            }

            var sb = new StringBuilder();
            while (true)
            {
                var trailing = 0;
                while (trailing < line.Length && line[line.Length - 1 - trailing] == '\\')
                {
                    trailing++;
                }
                if (trailing % 2 == 0)
                {
                    sb.Append(line);
                    break;
                }

                sb.Append(line, 0, line.Length - 1);
                if (i >= physical.Length)
                {
                    break;
                }
                line = physical[i++].TrimStart(' ', '\t', '\f');
            }
            yield return sb.ToString();
        }
    }

    private static string Unescape(string s)
    {
        if (!s.Contains('\\'))
        {
            return s;
        }
        var sb = new StringBuilder(s.Length);
        for (var x = 0; x < s.Length;)
        {
            var c = s[x++];
            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }
            if (x >= s.Length)
            {
                break;
            }
            c = s[x++];
            if (c == 'u')
            {
                if (x + 4 > s.Length || !IsHex4(s.AsSpan(x, 4)))
                {
                    throw new SettingsException("Malformed \\uxxxx encoding in .env");
                }
                sb.Append((char)int.Parse(s.AsSpan(x, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
                x += 4;
            }
            else
            {
                sb.Append(c switch { 't' => '\t', 'r' => '\r', 'n' => '\n', 'f' => '\f', _ => c });
            }
        }
        return sb.ToString();
    }

    private static bool IsHex4(ReadOnlySpan<char> s)
    {
        foreach (var c in s)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }
        return true;
    }

    public static string? Find(string? startDirectory)
    {
        if (string.IsNullOrEmpty(startDirectory))
        {
            return null;
        }

        for (var dir = new DirectoryInfo(startDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ".env");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }
}
