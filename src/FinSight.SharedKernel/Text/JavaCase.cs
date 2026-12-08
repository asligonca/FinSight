using System.Globalization;
using System.Text;

namespace FinSight.SharedKernel.Text;

// Java String.toLowerCase(Locale.ROOT) davranışı. .NET ToLowerInvariant 1:1 harf eşler; Java ise Unicode SpecialCasing uygular:
//  - 'İ' (U+0130) -> "i̇" (i + birleşik nokta U+0307)  — Java hatası değil, e-posta tekilliği için karar #2'nin çekirdeği
//  - Yunanca 'Σ' kelime sonunda 'ς', diğer yerlerde 'σ' (final sigma)
// Kullanıcı e-postası her yerde bununla küçültülür ki aynı adres iki farklı kayıt üretmesin ve Java veritabanıyla bire bir eşleşsin.
public static class JavaCase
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

    // Unicode "Final_Sigma": öncesinde harf (case-ignorable atlanarak) VAR, sonrasında harf YOK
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
}
