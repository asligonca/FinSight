namespace FinSight.SharedKernel.Web;

// Spring AuthenticationException karşılığı: kimlik doğrulanamadı -> 401 "Unauthorized" + WWW-Authenticate: Bearer.
// Token yok / sahte / süresi dolmuş hepsi AYNI cevap, iç sebep dışarı çıkmaz (Ders 40)
public class AuthenticationRequiredException : Exception
{
    public AuthenticationRequiredException()
        : base("Authentication required")
    {
    }

    public AuthenticationRequiredException(string message)
        : base(message)
    {
    }
}

// Spring BadCredentialsException: yanlış şifre ve olmayan email AYNI cevabı verir (user enumeration, Ders 33).
// Kayıt defteri en yakın tipi seçtiği için AuthenticationRequiredException'dan daha özel eşlemeye gider (Spring'deki gibi)
public sealed class BadCredentialsException : AuthenticationRequiredException
{
    public BadCredentialsException()
        : base("Bad credentials")
    {
    }
}
