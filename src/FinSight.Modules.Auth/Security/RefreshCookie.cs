using System.Globalization;

namespace FinSight.Modules.Auth.Security;

// Spring ResponseCookie karşılığı: Set-Cookie başlığını elle, Spring'in yazdığı biçim ve sırayla üretir
// (ASP.NET CookieOptions niteliklerin sırasını ve Max-Age/Expires davranışını farklı yazar).
public sealed class RefreshCookie
{
    private static readonly DateTimeOffset Epoch = DateTimeOffset.UnixEpoch;

    public RefreshCookie(string name, string value, string path, TimeSpan maxAge, DateTimeOffset now, bool secure, bool httpOnly, string sameSite)
    {
        ValidateValue(value);
        // SameSite ayardan gelir (Strict/Lax/None); başlığa olduğu gibi yazıldığı için ayraç/satır sonu başlık enjeksiyonu olur
        if (sameSite.AsSpan().IndexOfAny(";\r\n") >= 0)
        {
            throw new ArgumentException("SameSite contains an illegal character", nameof(sameSite));
        }

        Name = name;
        Value = value;
        Path = path;
        MaxAge = maxAge;
        Secure = secure;
        HttpOnly = httpOnly;
        SameSite = sameSite;
        // Spring: Max-Age > 0 ise Expires = şimdi + MaxAge, değilse epoch. Saat TimeProvider'dan (tek zaman kaynağı)
        Expires = maxAge > TimeSpan.Zero ? now + maxAge : Epoch;
    }

    public string Name { get; }

    public string Value { get; }

    public string Path { get; }

    public TimeSpan MaxAge { get; }

    public DateTimeOffset Expires { get; }

    public bool Secure { get; }

    public bool HttpOnly { get; }

    public string SameSite { get; }

    // `refresh_token=v; Path=/api/auth; Max-Age=N; Expires=<RFC1123>; Secure; HttpOnly; SameSite=Strict`
    public string ToSetCookieHeader()
    {
        var header = $"{Name}={Value}; Path={Path}; Max-Age={(long)MaxAge.TotalSeconds}; Expires={FormatHttpDate(Expires)}";
        if (Secure)
        {
            header += "; Secure";
        }
        if (HttpOnly)
        {
            header += "; HttpOnly";
        }
        if (SameSite.Length > 0)
        {
            header += $"; SameSite={SameSite}";
        }
        return header;
    }

    // Refresh token değeri log'a sızmasın: Set-Cookie için ToSetCookieHeader() açıkça çağrılır
    public override string ToString() => $"RefreshCookie[name={Name}, value=***, path={Path}, maxAge={(long)MaxAge.TotalSeconds}s]";

    // Spring HttpHeaders.formatDate: RFC 1123, her zaman GMT, gün/ay adları İngilizce
    private static string FormatHttpDate(DateTimeOffset value)
        => value.UtcDateTime.ToString("ddd, dd MMM yyyy HH':'mm':'ss 'GMT'", CultureInfo.InvariantCulture);

    // Spring Rfc6265Utils.validateCookieValue: boşluk, tırnak, virgül, noktalı virgül, ters bölü, kontrol ve ASCII dışı karakter yok
    private static void ValidateValue(string value)
    {
        var span = value.AsSpan();
        if (span.Length >= 2 && span[0] == '"' && span[^1] == '"')
        {
            span = span[1..^1];
        }
        foreach (var c in span)
        {
            var valid = c == 0x21 || (c >= 0x23 && c <= 0x2B) || (c >= 0x2D && c <= 0x3A) || (c >= 0x3C && c <= 0x5B) || (c >= 0x5D && c <= 0x7E);
            if (!valid)
            {
                throw new ArgumentException("Cookie value contains an illegal character", nameof(value));
            }
        }
    }
}
