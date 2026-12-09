using System.Globalization;

namespace FinSight.Modules.Auth.Security;

public sealed class RefreshCookie
{
    private static readonly DateTimeOffset Epoch = DateTimeOffset.UnixEpoch;

    public RefreshCookie(string name, string value, string path, TimeSpan maxAge, DateTimeOffset now, bool secure, bool httpOnly, string sameSite)
    {
        ValidateValue(value);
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

    public override string ToString() => $"RefreshCookie[name={Name}, value=***, path={Path}, maxAge={(long)MaxAge.TotalSeconds}s]";

    private static string FormatHttpDate(DateTimeOffset value)
        => value.UtcDateTime.ToString("ddd, dd MMM yyyy HH':'mm':'ss 'GMT'", CultureInfo.InvariantCulture);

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
