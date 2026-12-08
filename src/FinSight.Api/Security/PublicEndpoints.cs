namespace FinSight.Api.Security;

// Java SecurityConfig.authorizeHttpRequests: kimlik doğrulaması GEREKTİRMEYEN uçların tek, merkezi listesi (birebir).
// Geri kalan her şey (bilinmeyen yollar dahil) `anyRequest().authenticated()` = FallbackPolicy ile kilitlidir.
//
// Eşleşme Spring requestMatchers gibi KATI: yöntem + yol aynen (büyük/küçük harf duyarlı, sonda eğik çizgi YOK).
// ASP.NET yönlendirmesinin toleransları (case-insensitive, sondaki "/") burada kullanılmaz: "/api/auth/login/" ya da
// "GET /api/auth/login" Java'da izinli değildir, token'sız istek 401 alır. Liste kod gelişince controller'lara
// [AllowAnonymous] yazmak yerine burada tutulur: yeni bir ucun kazara açık kalması mümkün olmaz.
public static class PublicEndpoints
{
    private static readonly HashSet<(string Method, string Path)> MethodAndPath =
    [
        ("POST", "/api/auth/register"),
        ("POST", "/api/auth/login"),
        ("POST", "/api/auth/restore"),
        ("POST", "/api/auth/refresh"),
        ("POST", "/api/auth/logout"),
        ("POST", "/api/auth/google"),
        ("POST", "/api/auth/google/restore"),
        ("GET", "/api/health"),
        // Maildeki link (GET sayfa) ve doğrulama formu (POST). Token zaten gizli alanda taşınıyor
        ("GET", "/api/auth/verify-email"),
        ("POST", "/api/auth/verify-email"),
    ];

    // `requestMatchers("/error").permitAll()`: her yöntem. Spring'de hata sayfası yönlendirmesi içindi; burada karşılığı yok
    // (404 vb. ProblemDetailsMiddleware'de), liste yine de birebir tutuldu
    private static readonly HashSet<string> AnyMethodPaths = ["/error"];

    public static IReadOnlyCollection<(string Method, string Path)> Entries => MethodAndPath;

    public static bool IsPublic(string method, string? path)
        => path is not null && (AnyMethodPaths.Contains(path) || MethodAndPath.Contains((method, path)));
}
