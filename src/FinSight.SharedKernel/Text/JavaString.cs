namespace FinSight.SharedKernel.Text;

// Java String semantiği: Bean Validation ve servis kuralları .NET'in Trim/IsNullOrWhiteSpace'inden FARKLI kümeleri boşluk sayar.
public static class JavaString
{
    // String.trim(): baştaki/sondaki U+0020 ve altındaki TÜM kontrol karakterlerini atar (başka Unicode boşluğa dokunmaz)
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

    // String.isBlank(): Character.isWhitespace kümesi (NBSP U+00A0, U+2007, U+202F HARİÇ; U+001C-001F DAHİL)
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

    // Character.isWhitespace(int)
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
