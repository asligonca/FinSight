using System.Globalization;
using System.Text;

namespace FinSight.SharedKernel.Text;

public static class TextNormalizer
{
    public static string Lower(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var sb = new StringBuilder(value.Length);
        var runes = value.EnumerateRunes().ToArray();
        for (var i = 0; i < runes.Length; i++)
        {
            var r = runes[i];
            if (r.Value == 0x0130)
            {
                sb.Append("i̇");
            }
            else if (r.Value == 0x03A3)
            {
                sb.Append(IsFinalSigma(runes, i) ? 'ς' : 'σ');
            }
            else
            {
                sb.Append(Rune.ToLowerInvariant(r).ToString());
            }
        }
        return sb.ToString();
    }

    private static bool IsFinalSigma(Rune[] runes, int index)
    {
        var before = false;
        for (var j = index - 1; j >= 0; j--)
        {
            if (IsCaseIgnorable(runes[j]))
            {
                continue;
            }
            before = IsCased(runes[j]);
            break;
        }
        if (!before)
        {
            return false;
        }

        for (var j = index + 1; j < runes.Length; j++)
        {
            if (IsCaseIgnorable(runes[j]))
            {
                continue;
            }
            return !IsCased(runes[j]);
        }
        return true;
    }

    private static bool IsCased(Rune r) => Rune.GetUnicodeCategory(r) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter;

    private static bool IsCaseIgnorable(Rune r)
        => Rune.GetUnicodeCategory(r) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format
               or UnicodeCategory.ModifierLetter or UnicodeCategory.ModifierSymbol
           || r.Value is '\'' or '.' or ':' or 0x00B7 or 0x2018 or 0x2019 or 0x2024 or 0x2027;

    public static string Trim(string value)
    {
        var start = 0;
        var end = value.Length;
        while (start < end && value[start] <= ' ')
        {
            start++;
        }
        while (end > start && value[end - 1] <= ' ')
        {
            end--;
        }
        return value[start..end];
    }

    public static bool IsBlank(string? value)
    {
        if (value is null)
        {
            return false;
        }
        foreach (var rune in value.EnumerateRunes())
        {
            if (!IsWhitespace(rune.Value))
            {
                return false;
            }
        }
        return true;
    }

    public static bool IsWhitespace(int codePoint)
    {
        if (codePoint is ' ' or ' ' or ' ')
        {
            return false;
        }
        if (codePoint is >= 0x09 and <= 0x0D or >= 0x1C and <= 0x1F)
        {
            return true;
        }
        var category = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(codePoint);
        return category is System.Globalization.UnicodeCategory.SpaceSeparator
            or System.Globalization.UnicodeCategory.LineSeparator
            or System.Globalization.UnicodeCategory.ParagraphSeparator;
    }
}
