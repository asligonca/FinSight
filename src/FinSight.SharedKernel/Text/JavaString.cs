namespace FinSight.SharedKernel.Text;

public static class JavaString
{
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
