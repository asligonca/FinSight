using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace FinSight.SharedKernel.Validation;

// Hibernate Validator 8 AbstractEmailValidator + DomainNameUtil portu. Bilinçli olarak gevşektir: "user@localhost" GEÇERLİDİR
// (TLD zorunlu değil), RFC'nin tırnaklı yerel kısmı kabul edilir. Java ile aynı kararları vermesi için (ör. "a b@x.com" geçersiz,
// "a@b" geçerli) aynı kurallar uygulanır.
public static partial class HibernateEmailValidator
{
    private const int MaxLocalPartLength = 64;
    private const int MaxDomainLength = 255;

    // LOCAL_PART_ATOM + LOCAL_PART_INSIDE_QUOTES_ATOM (Java: CASE_INSENSITIVE, matches() = tam eşleşme)
    // Yerel kısım: atom(.atom)* ; atom = [harf rakam ! # $ % & ' * + / = ? ^ _ ` { | } ~ \u0080-\uFFFF -]+ ya da "tırnak içi"
    [GeneratedRegex(
        "\\A(?:[a-z0-9!#$%&'*+/=?^_`{|}~\\u0080-\\uFFFF-]+|\"(?:[a-z0-9!#$%&'*.(),<>\\[\\]:; @+/=?^_`{|}~\\u0080-\\uFFFF-]|\\\\\\\\|\\\\\")+\")" +
        "(?:\\.(?:[a-z0-9!#$%&'*+/=?^_`{|}~\\u0080-\\uFFFF-]+|\"(?:[a-z0-9!#$%&'*.(),<>\\[\\]:; @+/=?^_`{|}~\\u0080-\\uFFFF-]|\\\\\\\\|\\\\\")+\"))*\\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LocalPartPattern();

    // Alan adı: etiket = harf/rakam ile başlayıp biten, ortada '-' alabilen dizi (Java'nın iç içe niceleyicili deseninin AYNI DİLİ,
    // ama felaket geri izleme yok); etiketler '.' ile ayrılır
    [GeneratedRegex(
        "\\A[a-z\\u00a1-\\uffff0-9](?:[a-z\\u00a1-\\uffff0-9-]*[a-z\\u00a1-\\uffff0-9])?" +
        "(?:\\.[a-z\\u00a1-\\uffff0-9](?:[a-z\\u00a1-\\uffff0-9-]*[a-z\\u00a1-\\uffff0-9])?)*\\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DomainPattern();

    [GeneratedRegex(@"\A(?:(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.){3}(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Ipv4Pattern();

    public static bool IsValid(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        // Tırnaklı yerel kısım '@' içerebileceğinden SON '@' ayırıcıdır
        var split = value.LastIndexOf('@');
        if (split < 0)
        {
            return false;
        }

        var localPart = value[..split];
        var domainPart = value[(split + 1)..];
        return IsValidLocalPart(localPart) && IsValidDomain(domainPart);
    }

    private static bool IsValidLocalPart(string localPart)
        => localPart.Length <= MaxLocalPartLength && LocalPartPattern().IsMatch(localPart);

    private static bool IsValidDomain(string domain)
    {
        // Sondaki nokta geçersiz (IDN.toASCII noktayı yutacağı için ayrıca denetlenir)
        if (domain.EndsWith('.'))
        {
            return false;
        }

        // [IPv4] ya da [IPv6:...] biçimi
        if (domain.Length >= 2 && domain[0] == '[' && domain[^1] == ']')
        {
            var inner = domain[1..^1];
            if (inner.StartsWith("IPv6:", StringComparison.OrdinalIgnoreCase))
            {
                return IPAddress.TryParse(inner[5..], out var ip6) && ip6.AddressFamily == AddressFamily.InterNetworkV6;
            }
            return Ipv4Pattern().IsMatch(inner);
        }

        string ascii;
        try
        {
            ascii = new IdnMapping().GetAscii(domain);
        }
        catch (ArgumentException)
        {
            // Java IDN.toASCII IllegalArgumentException -> geçersiz
            return false;
        }

        return ascii.Length <= MaxDomainLength && DomainPattern().IsMatch(ascii);
    }

}
